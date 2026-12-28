import { KeyboardAvoidMode, NodeContent, display, window, promptAction } from '@kit.ArkUI';
import deviceInfo from '@ohos.deviceInfo';
import inputDevice from '@ohos.multimodalInput.inputDevice';
import pointer from '@ohos.multimodalInput.pointer';
import { accessibility } from '@kit.AccessibilityKit';
import { common } from '@kit.AbilityKit';
import { pasteboard } from '@kit.BasicServicesKit';
import { picker } from '@kit.CoreFileKit';
import { image } from '@kit.ImageKit';
import { util } from '@kit.ArkTS';
import { text } from '@kit.ArkGraphics2D';
import { hilog } from '@kit.PerformanceAnalysisKit';
import mxuiSample from 'libmxui_sample_host.so';

import { TAG, FULLSCREEN } from '../Options';
import { openClipboard, readClipboard, writeClipboard } from './MxuiClipboard';
import { MxuiBlockLayer, mxuiBlocks } from './MxuiBlock';
import { mxuiColorMode } from './MxuiColorMode';
import { MxuiFold } from './MxuiFold';
import { MxuiPasteLayer, PastePrompt, mxuiPaste } from './MxuiPaste';
import { MxuiServices } from './MxuiServices';
import { MxuiWebSurface, WebSlot, mxuiWebs } from './MxuiWeb';
import { MxuiWindows, dragKeys, receiveDrop, readAvoidArea, themeBackground } from './MxuiWindow';

interface MessageAction {
  text: string;
  result: number;
}

interface MessageBoxPayload {
  actions: MessageAction[];
  title?: string;
  message?: string;
}

enum FileDialogMode {
  Open = 0,
  SelectFolder = 1,
  Save = 2
}

interface FileDialogPayload {
  mode?: number;
  allowMultiple?: boolean;
  suggestedFileName?: string;
}

@Component
export struct MxuiHost {
  private rootSlot: NodeContent = new NodeContent();
  private hostWindow: window.Window | null = null;
  private pendingSystemBarsProps: window.SystemBarProperties | null = null;
  @State windowBg: string = '';
  @State nativeMode: ThemeColorMode = ThemeColorMode.SYSTEM;
  private explicitBars: boolean = false;
  private pointerHidden: boolean = false;
  private services: MxuiServices = new MxuiServices();
  private windows: MxuiWindows = new MxuiWindows();
  @State webSlots: WebSlot[] = [];
  @State pastePrompt: PastePrompt | undefined = undefined;
  @State blocked: boolean = false;
  private windowId: number = 0;
  @StorageProp('mxuiColorMode') colorMode: number = 1;

  private handleStringRequest(kind: string, _payload: string): string {
    try {
      if (kind === 'clipboardGet') {
        const board = pasteboard.getSystemPasteboard();
        const data = board.getDataSync();
        return data ? (data.getPrimaryText() ?? '') : '';
      }
    } catch (e) {
      hilog.warn(0x0002, TAG, 'handleStringRequest %{public}s failed: %{public}s', kind, JSON.stringify(e));
    }
    return '';
  }

  private async transferImage(write: boolean, payload: string, anchor: string): Promise<string> {
    const board = pasteboard.getSystemPasteboard();
    const helper = new util.Base64Helper();
    let bitmap: image.PixelMap | undefined = undefined;
    try {
      if (write) {
        const parts = payload.split(',');
        const width = Number(parts[0]);
        const height = Number(parts[1]);
        const bytes = helper.decodeSync(parts[2]);
        bitmap = await image.createPixelMap(bytes.buffer, {
          size: { width: width, height: height },
          srcPixelFormat: image.PixelMapFormat.RGBA_8888,
          pixelFormat: image.PixelMapFormat.RGBA_8888,
          alphaType: image.AlphaType.UNPREMUL
        });
        await board.setData(pasteboard.createData(pasteboard.MIMETYPE_PIXELMAP, bitmap));
        return '';
      }
      bitmap = (await openClipboard([pasteboard.MIMETYPE_PIXELMAP], anchor)).getPrimaryPixelMap();
      if (!bitmap) throw new Error('No clipboard image');
      const info = await bitmap.getImageInfo();
      const w = info.size.width;
      const h = info.size.height;
      if (info.pixelFormat !== image.PixelMapFormat.RGBA_8888 && info.pixelFormat !== image.PixelMapFormat.BGRA_8888) {
        throw new Error('Unsupported clipboard pixel format');
      }
      const layout = info.pixelFormat === image.PixelMapFormat.BGRA_8888 ? 'bgra' : 'rgba';
      const alpha = info.alphaType === image.AlphaType.PREMUL ? '-pre' : '';
      const buf = new ArrayBuffer(w * h * 4);
      await bitmap.readPixelsToBuffer(buf);
      return w + ',' + h + ',' + layout + alpha + ',' + helper.encodeToStringSync(new Uint8Array(buf));
    } finally {
      if (bitmap) await bitmap.release();
    }
  }

  private handleHostRequest(command: string, requestId: number, mode: number, payload: string): number {
    let kind = command;
    let anchor = '';
    if (command.startsWith('clipboardGet') && command.includes(':')) {
      const colon = command.indexOf(':');
      kind = command.substring(0, colon);
      anchor = command.substring(colon + 1);
    }
    try {
      if (kind === 'pasteDismiss') return mxuiPaste.finish(false) ? 0 : -1;
      if (kind === 'loadFont') {
        // Controls find the font by this name in the application's global collection.
        const split = payload.indexOf('\n');
        text.FontCollection.getGlobalInstance().loadFontSync(payload.substring(0, split), 'file://' + payload.substring(split + 1));
        return 0;
      }
      if (kind === 'nativeTheme') {
        // The theme, and the color mode to set when the choice of the application changed.
        const parts = payload.split(',');
        this.nativeMode = parts[0] === 'dark' ? ThemeColorMode.DARK : ThemeColorMode.LIGHT;
        // The pages of the sub-windows read it there.
        AppStorage.setOrCreate('mxuiNativeMode', this.nativeMode);
        if (this.hostWindow) this.applySystemBars(this.hostWindow);
        // Last: managed code can send this command again before it returns.
        return parts.length > 1 ? mxuiColorMode.set(Number(parts[1]), this.getUIContext().getHostContext() as common.UIAbilityContext) : 0;
      }
      if (kind === 'cursor') {
        // The style and the window it belongs to; zero is the main window.
        const parts = payload.split(',').map((part: string) => Number(part));
        const style = parts[0];
        if (!this.hostWindow || !Number.isInteger(style)) return -1;
        if (this.pointerHidden !== (style < 0)) {
          this.pointerHidden = style < 0;
          pointer.setPointerVisibleSync(!this.pointerHidden);
        }
        if (style >= 0) pointer.setPointerStyleSync(parts[1] || this.hostWindow.getWindowProperties().id, style as pointer.PointerStyle);
        return 0;
      }
      if (kind === 'clipboardSetImage' || kind === 'clipboardGetImage') {
        this.transferImage(kind === 'clipboardSetImage', payload, anchor)
          .then((value: string) => { mxuiSample.resolveAsyncResult(requestId, 0, value); })
          .catch(() => { mxuiSample.resolveAsyncResult(requestId, -1, ''); });
        return 0;
      }
      if (kind === 'clipboardSetData' || kind === 'clipboardGetData') {
        (kind === 'clipboardSetData' ? writeClipboard(payload) : readClipboard(payload, anchor))
          .then((value: string) => { mxuiSample.resolveAsyncResult(requestId, 0, value); })
          .catch((e: Error) => {
            hilog.warn(0x0002, TAG, '%{public}s failed: %{public}s', kind, e.message);
            mxuiSample.resolveAsyncResult(requestId, -1, '');
          });
        return 0;
      }
      if (kind === 'clipboardSet') {
        const board = pasteboard.getSystemPasteboard();
        const data = pasteboard.createData(pasteboard.MIMETYPE_TEXT_PLAIN, payload);
        board.setDataSync(data);
        return 0;
      }
      if (kind.startsWith('web') && kind.includes(':')) {
        const split = kind.indexOf(':');
        return mxuiWebs.handle(kind.substring(0, split), kind.substring(split + 1), requestId, payload);
      }

      const ctx = this.getUIContext().getHostContext() as common.UIAbilityContext;
      if (kind === 'openUri') {
        ctx.openLink(payload, { appLinkingOnly: false }).catch((e: Error) => {
          hilog.warn(0x0002, TAG, 'openLink failed: %{public}s', e.message);
        });
        return 0;
      }
      if (kind === 'systemBars') {
        const parts = payload.split(',');
        const hasColor = parts[1] === '1';
        this.explicitBars = hasColor;
        if (!hasColor) this.windowBg = '';
        const argb = Number(parts[2] ?? '0');
        const lightIcons = parts[3] === '1';
        const props: window.SystemBarProperties = {
          statusBarContentColor: lightIcons ? '#FFFFFF' : '#000000',
          navigationBarContentColor: lightIcons ? '#FFFFFF' : '#000000',
        };
        if (hasColor) {
          const hex = '#' + (argb & 0xFFFFFF).toString(16).padStart(6, '0').toUpperCase();
          if (FULLSCREEN) {
            this.windowBg = hex;
          }
          props.statusBarColor = FULLSCREEN ? '#00000000' : hex;
          props.navigationBarColor = FULLSCREEN ? '#00000000' : hex;
        }
        this.pendingSystemBarsProps = props;
        if (this.hostWindow) {
          this.applySystemBars(this.hostWindow);
        }
        return 0;
      }
      if (kind === 'messageBox') {
        const req: MessageBoxPayload = JSON.parse(payload) as MessageBoxPayload;
        const buttons: promptAction.Button[] = req.actions.map((action: MessageAction, i: number): promptAction.Button => {
          return { text: action.text, color: i === 0 ? '#145CB8' : '#666666' };
        });
        promptAction.showDialog({
          title: req.title ?? 'Mxui',
          message: req.message ?? '',
          buttons: buttons
        }).then((res) => {
          const result = req.actions[res.index]?.result ?? 0;
          mxuiSample.resolveAsyncResult(requestId, result, String(result));
        }).catch(() => {
          mxuiSample.resolveAsyncResult(requestId, 0, '0');
        });
        return 0;
      }
      if (kind === 'fileDialog') {
        const req: FileDialogPayload = JSON.parse(payload) as FileDialogPayload;
        const docPicker = new picker.DocumentViewPicker(ctx);
        if (mode === FileDialogMode.Save) {
          const saveOpts = new picker.DocumentSaveOptions();
          if (req.suggestedFileName) {
            saveOpts.newFileNames = [req.suggestedFileName];
          }
          docPicker.save(saveOpts).then((uris: string[]) => {
            mxuiSample.resolveAsyncResult(requestId, 0, JSON.stringify(uris));
          }).catch((e: Object) => {
            hilog.warn(0x0002, TAG, 'fileDialog save failed: %{public}s', JSON.stringify(e));
            mxuiSample.resolveAsyncResult(requestId, 0, '[]');
          });
        } else {
          if (mode !== FileDialogMode.Open && mode !== FileDialogMode.SelectFolder) {
            return -1;
          }
          const selectOpts = new picker.DocumentSelectOptions();
          selectOpts.selectMode = mode === FileDialogMode.SelectFolder ?
            picker.DocumentSelectMode.FOLDER : picker.DocumentSelectMode.FILE;
          selectOpts.maxSelectNumber = req.allowMultiple ? 10 : 1;
          docPicker.select(selectOpts).then((uris: string[]) => {
            mxuiSample.resolveAsyncResult(requestId, 0, JSON.stringify(uris));
          }).catch(() => {
            mxuiSample.resolveAsyncResult(requestId, 0, '[]');
          });
        }
        return 0;
      }
      if (kind.startsWith('window') && kind !== 'windowSnapshot') return this.windows.handle(kind, payload, ctx);
      return this.services.handle(kind, requestId, payload, ctx);
    } catch (e) {
      hilog.warn(0x0002, TAG, 'handleHostRequest %{public}s failed: %{public}s', kind, JSON.stringify(e));
    }
    return -1;
  }

  private applySystemBars(win: window.Window): void {
    // The navigation inset can expose the window outside the ArkUI content bounds.
    win.setWindowBackgroundColor(this.windowBackground());
    if (!this.explicitBars) {
      const ink = this.darkTheme() ? '#FFFFFF' : '#000000';
      this.pendingSystemBarsProps = {
        statusBarContentColor: ink, navigationBarContentColor: ink,
        statusBarColor: FULLSCREEN ? '#00000000' : this.windowBackground(),
        navigationBarColor: FULLSCREEN ? '#00000000' : this.windowBackground()
      };
    }
    if (this.pendingSystemBarsProps) {
      win.setWindowSystemBarProperties(this.pendingSystemBarsProps).catch(() => {});
    }
  }

  private darkTheme(): boolean {
    return this.nativeMode === ThemeColorMode.SYSTEM ? this.colorMode === 0 : this.nativeMode === ThemeColorMode.DARK;
  }

  private windowBackground(): string {
    return this.windowBg || themeBackground(this.darkTheme());
  }

  private pushAvoidArea(win: window.Window): void {
    readAvoidArea(win);
  }

  private readonly fold: MxuiFold = new MxuiFold();
  private deviceRevision: number = 0;
  private hasPointer: boolean = false;
  private keyboard: number = -1;

  private reducedMotion: number = -1;
  private readonly motionChanged = (enabled: boolean): void => {
    this.reducedMotion = enabled ? 1 : 0;
    this.updateDevice();
  };

  private readonly updateDevice = (): void => {
    if (!this.hostWindow) return;
    const displayInfo = display.getDefaultDisplaySync();
    const rect = this.hostWindow.getWindowProperties().windowRect;
    let fold = 0;
    try { fold = display.getFoldDisplayMode(); } catch (_) {}
    let form = 0;
    switch (deviceInfo.deviceType) {
      case 'phone': form = 1; break;
      case 'tablet': form = 2; break;
      case '2in1':
      case 'pc': form = 3; break;
      case 'tv': form = 4; break;
    }
    mxuiSample.updateDevice(form, Math.min(rect.width, rect.height) / displayInfo.densityPixels, fold, this.hasPointer, this.reducedMotion, this.keyboard);
  };

  private readonly scanDevices = (): void => {
    const revision = ++this.deviceRevision;
    inputDevice.getDeviceList().then((ids: number[]) => {
      if (revision !== this.deviceRevision || !this.hostWindow) return;
      let incomplete = false;
      let physical = false;
      let pointer = false;
      for (const id of ids) {
        try {
          const device = inputDevice.getDeviceInfoSync(id);
          if (deviceInfo.sdkApiVersion >= 23 && device.isVirtual) continue;
          const sources = device.sources;
          if (sources.includes('mouse') || sources.includes('touchpad')) pointer = true;
          if (sources.includes('keyboard') &&
              inputDevice.getKeyboardTypeSync(id) === inputDevice.KeyboardType.ALPHABETIC_KEYBOARD) {
            // Older APIs cannot tell an emulated keyboard from a physical one.
            if (deviceInfo.sdkApiVersion >= 23) physical = true;
            else incomplete = true;
          }
        } catch (_) { incomplete = true; }
      }
      this.hasPointer = pointer;
      this.keyboard = physical ? 1 : (incomplete ? -1 : 0);
      this.updateDevice();
    }).catch(() => {
      if (revision !== this.deviceRevision || !this.hostWindow) return;
      this.keyboard = -1;
      this.updateDevice();
    });
  };

  private readonly onSize = (size: window.Size): void => {
    if (this.hostWindow) {
      // Before the page lays out again, so that a dialog does not stay in its old place for longer than needed.
      this.windows.arrange(this.hostWindow);
      mxuiSample.updateWindowSize(size.width, size.height, display.getDefaultDisplaySync().densityPixels);
      this.fold.update();
      this.updateDevice();
      this.pushAvoidArea(this.hostWindow);
    }
  };

  private readonly onArea = (): void => {
    if (this.hostWindow) {
      this.pushAvoidArea(this.hostWindow);
    }
  };

  private readonly onAccessibility = (enabled: boolean): void => {
    mxuiSample.updateAccessibility(enabled);
  };

  private readonly onWindowEvent = (event: window.WindowEventType): void => {
    if (!this.hostWindow) {
      return;
    }
    // The device may have been folded or turned while the application was in the background.
    if (event === window.WindowEventType.WINDOW_SHOWN) this.windows.arrange(this.hostWindow);
    if (event === window.WindowEventType.WINDOW_ACTIVE || event === window.WindowEventType.WINDOW_INACTIVE) {
      mxuiSample.updateFocus(event === window.WindowEventType.WINDOW_ACTIVE);
      if (event === window.WindowEventType.WINDOW_INACTIVE) mxuiPaste.leave(0);
      if (event === window.WindowEventType.WINDOW_ACTIVE) {
        // The device may have been folded while this window was in the background.
        this.fold.update();
        try { this.scanDevices(); } catch (_) {}
      }
    }
  };

  aboutToAppear(): void {
    mxuiWebs.open(0, (slots: WebSlot[]) => { this.webSlots = slots; });
    mxuiPaste.open(0, (prompt: PastePrompt | undefined) => { this.pastePrompt = prompt; });
    try {
      const ctx = this.getUIContext().getHostContext() as common.UIAbilityContext;
      const main = ctx.windowStage.getMainWindowSync();
      this.hostWindow = main;
      mxuiSample.setHostBridgeHandler((kind: string, reqId: number, mode: number, payload: string): number => {
        return this.handleHostRequest(kind, reqId, mode, payload);
      });
      mxuiSample.setHostStringHandler((kind: string, payload: string): string => {
        return this.handleStringRequest(kind, payload);
      });
      const properties = main.getWindowProperties();
      this.windowId = properties.id;
      mxuiBlocks.open(this.windowId, (blocked: boolean) => { this.blocked = blocked; });
      const bounds = properties.windowRect;
      const density = display.getDefaultDisplaySync().densityPixels;
      const rc = mxuiSample.attachNodeContent(this.rootSlot, bounds.width, bounds.height, density, properties.id);
      if (rc !== 0) {
        hilog.error(0x0002, TAG, 'attachNodeContent failed %{public}d', rc);
        return;
      }
      main.on('windowEvent', this.onWindowEvent);
      if (deviceInfo.sdkApiVersion >= 14) {
        // Returning true keeps the window. Phones have no close button and may not support the event.
        try { ctx.windowStage.on('windowStageClose', () => !mxuiSample.closeRequested(this.windowId)); } catch (_) {}
      }
      if (deviceInfo.sdkApiVersion >= 23) {
        try {
          accessibility.onAnimationReduceStateChange(this.motionChanged);
          this.reducedMotion = accessibility.isAnimationReduceEnabledSync() ? 1 : 0;
        } catch (_) {}
      }
      this.updateDevice();
      try { display.on('foldDisplayModeChange', this.updateDevice); } catch (_) {}
      this.fold.start(main, this.windowId, true);
      try { inputDevice.on('change', this.scanDevices); } catch (_) {}
      try { this.scanDevices(); } catch (_) {}
      main.on('windowSizeChange', this.onSize);
      main.on('avoidAreaChange', this.onArea);
      mxuiSample.updateFocus(main.isFocused());
      try {
        accessibility.on('accessibilityStateChange', this.onAccessibility);
        this.onAccessibility(accessibility.isOpenAccessibilitySync());
      } catch (e) {
        hilog.warn(0x0002, TAG, 'Accessibility state unavailable');
      }
      this.applySystemBars(main);
      try { this.getUIContext().setKeyboardAvoidMode(KeyboardAvoidMode.RESIZE); } catch (_) {}
      // Managed code insets the content itself. A page the system already moved below the
      // status bar would be offset twice. FULLSCREEN only selects transparent system bars.
      main.setWindowLayoutFullScreen(true).then(this.onArea).catch(this.onArea);
    } catch (e) {
      hilog.error(0x0002, TAG, 'attachNodeContent failed: %{public}s', JSON.stringify(e));
    }
  }

  aboutToDisappear(): void {
    mxuiWebs.close(0);
    mxuiPaste.close(0);
    mxuiBlocks.close(this.windowId);
    const main = this.hostWindow;
    this.hostWindow = null;
    if (this.pointerHidden) {
      this.pointerHidden = false;
      try { pointer.setPointerVisibleSync(true); } catch (_) {}
    }
    this.deviceRevision++;
    this.hasPointer = false;
    this.reducedMotion = -1;
    this.keyboard = -1;
    if (deviceInfo.sdkApiVersion >= 23) {
      try { accessibility.offAnimationReduceStateChange(this.motionChanged); } catch (_) {}
    }
    try { display.off('foldDisplayModeChange', this.updateDevice); } catch (_) {}
    this.fold.stop();
    try { inputDevice.off('change', this.scanDevices); } catch (_) {}
    if (main) {
      try {
        accessibility.off('accessibilityStateChange', this.onAccessibility);
      } catch (e) {
        hilog.warn(0x0002, TAG, 'Accessibility listener unavailable');
      }
      try {
        main.off('windowEvent', this.onWindowEvent);
        main.off('windowSizeChange', this.onSize);
        main.off('avoidAreaChange', this.onArea);
      } catch (e) {
        hilog.warn(0x0002, TAG, 'Window already destroyed: %{public}s', JSON.stringify(e));
      } finally {
        mxuiSample.destroyStage();
      }
    }
  }

  build() {
    Stack({ alignContent: Alignment.TopStart }) {
      WithTheme({ colorMode: this.nativeMode }) {
        ContentSlot(this.rootSlot)
      }

      ForEach(this.webSlots, (slot: WebSlot) => {
        MxuiWebSurface({ slot: slot })
      }, (slot: WebSlot) => slot.tag)

      if (this.pastePrompt) {
        MxuiPasteLayer({ prompt: this.pastePrompt })
      }

      if (this.blocked) {
        MxuiBlockLayer({ windowId: this.windowId })
      }
    }
    .onSizeChange((_old: SizeOptions, size: SizeOptions) => {
      mxuiPaste.resize(0, Number(size.width), Number(size.height));
    })
    .width('100%')
    .height('100%')
    .backgroundColor(this.windowBackground())
    .onDragEnter((event: DragEvent) => {
      mxuiSample.routeDrop(0, event.getWindowX(), event.getWindowY(), '', '', '', dragKeys(event));
    })
    .onDragMove((event: DragEvent) => {
      mxuiSample.routeDrop(1, event.getWindowX(), event.getWindowY(), '', '', '', dragKeys(event));
    })
    .onDragLeave(() => { mxuiSample.routeDrop(2, 0, 0, '', '', '', 0); })
    .onDrop((event: DragEvent) => { receiveDrop(event); })
  }
}
