import { display, window } from '@kit.ArkUI';
import deviceInfo from '@ohos.deviceInfo';
import mxuiHost from 'libmxui_sample_host.so';

// HarmonyOSAsyncRequests.FoldReport
const FOLD_REPORT = -1;

/** The user arranges the windows, as on a computer or on a tablet in that mode. */
export function hasFreeWindows(win: window.Window): boolean {
  return deviceInfo.sdkApiVersion >= 22 ? win.isInFreeWindowMode() :
    deviceInfo.deviceType === '2in1' || deviceInfo.deviceType === 'pc';
}

let mainWindow: window.Window | undefined = undefined;

/** Phones show a floating application and its sub-windows smaller than they believe to be, and no interface tells by how
 * much. */
function isScaled(): boolean {
  try {
    return mainWindow !== undefined && mainWindow.getWindowStatus() === window.WindowStatusType.FLOATING && !hasFreeWindows(mainWindow);
  } catch (_) {
    return false;
  }
}

/**
 * Tells managed code how far the device is folded and where the creases are, for one window. It only passes on what the
 * system says; managed code works out which creases cross the window. Does nothing on a device without a fold.
 */
export class MxuiFold {
  private win: window.Window | undefined = undefined;
  private id: number = 0;
  private last: string = '';

  /** After the window size, so that managed code never combines a new crease with the old size. */
  readonly update = (): void => {
    if (!this.win) return;
    const report = this.read(this.win);
    if (report === this.last) return;
    this.last = report;
    mxuiHost.resolveAsyncResult(FOLD_REPORT, this.id, report);
  };

  start(win: window.Window, id: number, main: boolean = false): void {
    try {
      if (!display.isFoldable()) return;
    } catch (_) {
      return;
    }
    this.win = win;
    this.id = id;
    if (main) mainWindow = win;
    // The posture changes before the screen does, and turning by 180 degrees changes no size.
    try { display.on('foldStatusChange', this.update); } catch (_) {}
    try { display.on('foldDisplayModeChange', this.update); } catch (_) {}
    try { display.on('change', this.update); } catch (_) {}
    try { win.on('windowRectChange', this.update); } catch (_) {}
    try { mainWindow?.on('windowStatusChange', this.update); } catch (_) {}
    this.update();
  }

  stop(): void {
    const win = this.win;
    if (!win) return;
    this.win = undefined;
    this.last = '';
    try { display.off('foldStatusChange', this.update); } catch (_) {}
    try { display.off('foldDisplayModeChange', this.update); } catch (_) {}
    try { display.off('change', this.update); } catch (_) {}
    try { win.off('windowRectChange', this.update); } catch (_) {}
    try { mainWindow?.off('windowStatusChange', this.update); } catch (_) {}
    if (win === mainWindow) mainWindow = undefined;
  }

  private read(win: window.Window): string {
    try {
      const screen = display.getDefaultDisplaySync();
      const properties = win.getWindowProperties();
      const place = properties.windowRect;
      const parts: number[] = [display.getFoldStatus(), 0, screen.width, screen.height, place.left, place.top];
      // A window on another screen has no crease.
      if (properties.displayId !== undefined && properties.displayId !== screen.id) return parts.join(',');
      // Rather no crease than one in the wrong place.
      if (isScaled()) return parts.join(',');
      let region: display.FoldCreaseRegion | undefined = undefined;
      if (deviceInfo.sdkApiVersion >= 20) {
        try {
          region = screen.getLiveCreaseRegion();
          parts[1] = 1;
        } catch (_) {}
      }
      // Before API 20 the region does not turn with the screen.
      region = region ?? display.getCurrentFoldCreaseRegion();
      for (const crease of region.creaseRects) {
        parts.push(crease.left, crease.top, crease.width, crease.height);
      }
      return parts.join(',');
    } catch (_) {
      return '';
    }
  }
}
