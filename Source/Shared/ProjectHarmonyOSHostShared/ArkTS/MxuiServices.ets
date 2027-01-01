import { abilityAccessCtrl, common, Permissions, wantAgent } from '@kit.AbilityKit';
import { backgroundTaskManager } from '@kit.BackgroundTasksKit';
import { fileIo } from '@kit.CoreFileKit';
import { image } from '@kit.ImageKit';
import { util } from '@kit.ArkTS';
import print from '@ohos.print';
import mxuiHost from 'libmxui_sample_host.so';
import { MxuiServiceExtension } from './MxuiServiceExtension';
import { createMxuiServiceExtensions } from './MxuiServiceRegistry';

interface PrintRequest {
  path: string;
  title: string;
  paper: string;
  width: number;
  height: number;
  landscape: boolean;
  color: boolean;
  duplex: number;
}

class PrintAdapter implements print.PrintDocumentAdapter {
  private path: string;
  private requestId: number;

  constructor(path: string, requestId: number) {
    this.path = path;
    this.requestId = requestId;
  }

  onStartLayoutWrite(jobId: string, _old: print.PrintAttributes, _next: print.PrintAttributes, fd: number,
    done: (jobId: string, result: print.PrintFileCreationState) => void): void {
    // The managed side already rendered the pages; the panel scales them to another paper.
    fileIo.copyFile(this.path, fd)
      .then(() => { done(jobId, print.PrintFileCreationState.PRINT_FILE_CREATED); })
      .catch(() => { done(jobId, print.PrintFileCreationState.PRINT_FILE_CREATION_FAILED); });
  }

  onJobStateChanged(_jobId: string, state: print.PrintDocumentAdapterState): void {
    // A blocked task can still continue. Later reports for a finished request are ignored.
    if (state !== print.PrintDocumentAdapterState.PRINT_TASK_BLOCK) {
      mxuiHost.resolveAsyncResult(this.requestId, state, '');
    }
  }
}

async function snapshotWindow(context: common.UIAbilityContext, region: number[]): Promise<string> {
  const pixels = await context.windowStage.getMainWindowSync().snapshot();
  const packer = image.createImagePacker();
  try {
    if (region.length === 4) {
      const size = pixels.getImageInfoSync().size;
      if (region[0] + region[2] > size.width || region[1] + region[3] > size.height) return '';
      await pixels.crop({ x: region[0], y: region[1], size: { width: region[2], height: region[3] } });
    }
    const png = await packer.packToData(pixels, { format: 'image/png', quality: 100 });
    return new util.Base64Helper().encodeToStringSync(new Uint8Array(png));
  } finally {
    packer.release();
    pixels.release();
  }
}

// Keeps the process running in the background. The application declares ohos.permission.KEEP_BACKGROUND_RUNNING
// and the background mode of its ability; otherwise the system refuses the request.
async function startRecordingTask(context: common.UIAbilityContext): Promise<void> {
  const info: wantAgent.WantAgentInfo = {
    wants: [{ bundleName: context.abilityInfo.bundleName, abilityName: context.abilityInfo.name }],
    actionType: wantAgent.OperationType.START_ABILITY,
    requestCode: 0,
    actionFlags: [wantAgent.WantAgentFlags.UPDATE_PRESENT_FLAG]
  };
  const agent = await wantAgent.getWantAgent(info);
  await backgroundTaskManager.startBackgroundRunning(context,
    backgroundTaskManager.BackgroundMode.AUDIO_RECORDING, agent);
}

async function stopBackgroundTask(context: common.UIAbilityContext): Promise<void> {
  await backgroundTaskManager.stopBackgroundRunning(context);
}

/** Requests of the optional managed bridges. Returns -1 for commands of other owners. */
export class MxuiServices {
  private readonly extensions: MxuiServiceExtension[];

  constructor(extensions: MxuiServiceExtension[] = createMxuiServiceExtensions()) {
    this.extensions = extensions;
  }

  handle(kind: string, requestId: number, payload: string, context: common.UIAbilityContext): number {
    if (kind === 'permission') {
      abilityAccessCtrl.createAtManager().requestPermissionsFromUser(context, [payload as Permissions]).then((result) => {
        const granted = result.authResults.every((state: number) =>
          state === abilityAccessCtrl.GrantStatus.PERMISSION_GRANTED);
        mxuiHost.resolveAsyncResult(requestId, granted ? 0 : 1, '');
      }).catch((e: Error) => { mxuiHost.resolveAsyncResult(requestId, -1, e.message ?? ''); });
      return 0;
    }
    if (kind === 'backgroundTask') {
      const done = payload === 'recording' ? startRecordingTask(context) : stopBackgroundTask(context);
      done.then(() => { mxuiHost.resolveAsyncResult(requestId, 0, ''); }).catch((e: Error) => {
        console.warn(`Mxui background task '${payload}': ${e.message}`);
        mxuiHost.resolveAsyncResult(requestId, -1, e.message ?? '');
      });
      return 0;
    }
    if (kind === 'windowSnapshot') {
      const region = payload ? payload.split(',').map((part: string) => Number(part)) : [];
      snapshotWindow(context, region).then((png: string) => {
        mxuiHost.resolveAsyncResult(requestId, png ? 0 : 1, png);
      }).catch(() => { mxuiHost.resolveAsyncResult(requestId, -1, ''); });
      return 0;
    }
    if (kind === 'print') {
      const request: PrintRequest = JSON.parse(payload) as PrintRequest;
      print.print(request.title, new PrintAdapter(request.path, requestId), {
        copyNumber: 1,
        pageSize: { id: 'MXUI', name: request.paper, width: request.width, height: request.height },
        directionMode: request.landscape ? print.PrintDirectionMode.DIRECTION_MODE_LANDSCAPE :
          print.PrintDirectionMode.DIRECTION_MODE_PORTRAIT,
        colorMode: request.color ? print.PrintColorMode.COLOR_MODE_COLOR : print.PrintColorMode.COLOR_MODE_MONOCHROME,
        duplexMode: request.duplex as print.PrintDuplexMode
      }, context).catch((e: Error) => {
        mxuiHost.resolveAsyncResult(requestId, -1, e.message ?? 'print failed');
      });
      return 0;
    }
    for (let i = 0; i < this.extensions.length; i++) {
      const result = this.extensions[i].handle(kind, requestId, payload, context);
      if (result !== -1) return result;
    }
    return -1;
  }
}
