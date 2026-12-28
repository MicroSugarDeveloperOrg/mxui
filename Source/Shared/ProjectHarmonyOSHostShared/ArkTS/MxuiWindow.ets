import { KeyboardAvoidMode, NodeContent, display, window } from '@kit.ArkUI';
import { common } from '@kit.AbilityKit';
import deviceInfo from '@ohos.deviceInfo';
import unifiedDataChannel from '@ohos.data.unifiedDataChannel';
import { hilog } from '@kit.PerformanceAnalysisKit';
import { MxuiBlockLayer, mxuiBlocks } from './MxuiBlock';
import { MxuiFold, hasFreeWindows } from './MxuiFold';
import { MxuiPasteLayer, PastePrompt, mxuiPaste } from './MxuiPaste';
import mxuiHost from 'libmxui_sample_host.so';

import { TAG, FULLSCREEN } from '../Options';
import { MxuiWebSurface, WebSlot, mxuiWebs } from './MxuiWeb';

const CTRL = 1, SHIFT = 2, ALT = 4;

interface OpenRequest {
  token: number;
  owner: number;
  title: string;
  width: number;
  height: number;
  center: boolean;
  decor: boolean;
}

/** Where a sub-window belongs while the whole screen is there for it. Sizes and positions are in pixels. */
interface Placement {
  win: window.Window;
  /** The id of the owning sub-window; zero is the main window. */
  owner: number;
  /** The system knows no owner, so this window is hidden, shown and closed with it here. */
  apart: boolean;
  /** Zero takes a part of the owner. */
  width: number;
  height: number;
  center: boolean;
  /** Where the system opened a window that is not centered. */
  left?: number;
  top?: number;
  /** Asked for last. The system reports a new place some time after it was asked for. */
  asked?: window.Rect;
  last: Promise<void>;
}

/** Keeps a sub-window on the area of the application: over its owner or where it was, and never larger than the area. */
export function placeWindow(place: Placement, owner: window.Rect, area?: window.Rect): window.Rect {
  const wanted: window.Rect = {
    left: 0, top: 0,
    width: place.width || Math.round(owner.width * 0.6),
    height: place.height || Math.round(owner.height * 0.6)
  };
  if (area) {
    wanted.width = Math.min(wanted.width, area.width);
    wanted.height = Math.min(wanted.height, area.height);
  }
  wanted.left = place.center ? owner.left + Math.round((owner.width - wanted.width) / 2) : place.left ?? owner.left;
  wanted.top = place.center ? owner.top + Math.round((owner.height - wanted.height) / 2) : place.top ?? owner.top;
  if (area) {
    wanted.left = Math.max(area.left, Math.min(wanted.left, area.left + area.width - wanted.width));
    wanted.top = Math.max(area.top, Math.min(wanted.top, area.top + area.height - wanted.height));
  }
  return wanted;
}

function sameRect(a: window.Rect, b: window.Rect): boolean {
  return a.left === b.left && a.top === b.top && a.width === b.width && a.height === b.height;
}

/** What a window shows where the application draws nothing. */
export function themeBackground(dark: boolean): string {
  return dark ? (FULLSCREEN ? '#141414' : '#202020') : '#FFFFFF';
}

export function readAvoidArea(win: window.Window, id?: number): void {
  try {
    const sys = win.getWindowAvoidArea(window.AvoidAreaType.TYPE_SYSTEM);
    const nav = win.getWindowAvoidArea(window.AvoidAreaType.TYPE_NAVIGATION_INDICATOR);
    const ime = win.getWindowAvoidArea(window.AvoidAreaType.TYPE_KEYBOARD);
    mxuiHost.updateAvoidArea(sys.leftRect.width, sys.topRect.height, sys.rightRect.width,
      Math.max(sys.bottomRect.height, nav.bottomRect.height), ime.bottomRect.height, id);
  } catch (e) {
    hilog.warn(0x0002, TAG, 'getWindowAvoidArea failed: %{public}s', JSON.stringify(e));
  }
}

/** ModifierKeys of the managed side: Ctrl, Shift and Alt. The system reports no other keys. */
export function dragKeys(event: DragEvent): number {
  const down = (key: string): boolean => {
    try {
      return event.getModifierKeyState?.([key]) === true;
    } catch (_) {
      return false;
    }
  };
  return (down('Ctrl') ? CTRL : 0) | (down('Shift') ? SHIFT : 0) | (down('Alt') ? ALT : 0);
}

export function receiveDrop(event: DragEvent, id?: number): void {
  let text = '';
  let html = '';
  const files: string[] = [];
  try {
    const records = event.getData().getRecords();
    for (const record of records) {
      if (record instanceof unifiedDataChannel.PlainText) {
        text = record.textContent;
      } else if (record instanceof unifiedDataChannel.HTML) {
        html = record.htmlContent;
        if (!text) text = record.plainContent ?? '';
      } else if (record instanceof unifiedDataChannel.File) {
        files.push(record.uri);
      }
    }
  } catch (_) {}
  const accepted = mxuiHost.routeDrop(3, event.getWindowX(), event.getWindowY(), text, html, files.join('\n'), dragKeys(event), id);
  event.setResult(accepted ? DragResult.DRAG_SUCCESSFUL : DragResult.DRAG_FAILED);
}

/** System sub-windows requested by managed code. Each loads the MxuiWindow page below. */
export class MxuiWindows {
  private open: Map<number, window.Window> = new Map();
  // By the token of the request, for windows whose owner is still opening.
  private created: Map<number, Promise<window.Window>> = new Map();
  private hidden: Set<number> = new Set();
  // In the order of creation, so an owner comes before its dialogs.
  private places: Map<number, Placement> = new Map();

  /** The part of the screen the application has, or nothing where the user arranges the windows. */
  private area(main: window.Window): window.Rect | undefined {
    try {
      if (hasFreeWindows(main) || main.getWindowStatus() === window.WindowStatusType.FLOATING) return undefined;
      return main.getWindowProperties().windowRect;
    } catch (_) {
      return undefined;
    }
  }

  private async move(win: window.Window, left: number, top: number): Promise<void> {
    if (deviceInfo.sdkApiVersion >= 13) {
      try {
        // moveWindowTo counts from the owner unless the windows are free.
        await win.moveWindowToGlobal(left, top);
        return;
      } catch (_) {}
    }
    await win.moveWindowTo(left, top);
  }

  /** The screen was folded, unfolded, turned or divided. The system leaves the sub-windows where they were, which can be
   * outside the new screen. */
  arrange(main: window.Window): void {
    if (this.places.size === 0) return;
    const area = this.area(main);
    if (!area) return;
    const rects: Map<number, window.Rect> = new Map();
    this.places.forEach((place: Placement, id: number) => {
      try {
        const now = place.win.getWindowProperties().windowRect;
        if (!place.center && place.left === undefined) {
          place.left = now.left;
          place.top = now.top;
        }
        const wanted = placeWindow(place, rects.get(place.owner) ?? area, area);
        rects.set(id, wanted);
        // A minimized window is placed when it is shown again.
        if (this.hidden.has(id)) return;
        // One after the other: folding can report several sizes, and the last one counts.
        place.last = place.last.then(async () => {
          if (place.asked && sameRect(place.asked, wanted) && sameRect(place.win.getWindowProperties().windowRect, wanted)) return;
          const resized = !place.asked || place.asked.width !== wanted.width || place.asked.height !== wanted.height ||
            now.width !== wanted.width || now.height !== wanted.height;
          place.asked = wanted;
          if (resized) await place.win.resize(wanted.width, wanted.height);
          await this.move(place.win, wanted.left, wanted.top);
        }).catch((e: Error) => {
          hilog.warn(0x0002, TAG, 'Placing a window failed: %{public}s', JSON.stringify(e));
        });
      } catch (e) {
        hilog.warn(0x0002, TAG, 'Placing a window failed: %{public}s', JSON.stringify(e));
      }
    });
  }

  // Requests whose window the system could not create under its owner.
  private apart: Set<number> = new Set();

  private async createSystemWindow(request: OpenRequest, context: common.UIAbilityContext): Promise<window.Window> {
    const owner = await this.findOwner(request.owner);
    const options: window.SubWindowOptions = { title: request.title, decorEnabled: request.decor };
    const name = `mxui${request.token}`;
    if (owner) {
      // Phones allow one level of sub-windows. They answer a request for a second one with nothing, not with an error.
      try {
        const nested: window.Window | undefined = await owner.createSubWindowWithOptions(name, options);
        if (nested) return nested;
      } catch (e) {
        hilog.info(0x0002, TAG, 'No sub-window under a sub-window: %{public}s', JSON.stringify(e));
      }
      this.apart.add(request.token);
    }
    return await context.windowStage.createSubWindowWithOptions(name, options);
  }

  /** The windows that only this class knows to belong to the window. */
  private followers(id: number): number[] {
    const found: number[] = [];
    this.places.forEach((place: Placement, follower: number) => {
      if (place.apart && place.owner === id) found.push(follower);
    });
    return found;
  }

  private hideFollowers(id: number): void {
    for (const follower of this.followers(id)) {
      this.places.get(follower)?.win.minimize().catch(() => {});
      this.hideFollowers(follower);
    }
  }

  private async showFollowers(id: number): Promise<void> {
    for (const follower of this.followers(id)) {
      // The application hid this one itself.
      if (this.hidden.has(follower)) continue;
      await this.places.get(follower)?.win.showWindow();
      await this.showFollowers(follower);
    }
  }

  private async findOwner(id: number): Promise<window.Window | undefined> {
    if (id === 0) return undefined;
    const owner = id < 0 ? await this.created.get(id) : this.open.get(id);
    if (!owner) throw new Error('The owner has closed.');
    return owner;
  }

  // The page never appeared, so managed code knows the window by its token only.
  private abandon(token: number): void {
    mxuiHost.attachWindow(new NodeContent(), 0, 0, 1, 0, token);
  }

  private async create(request: OpenRequest, context: common.UIAbilityContext): Promise<void> {
    const creating = this.createSystemWindow(request, context);
    this.created.set(request.token, creating);
    const win = await creating;
    const id = win.getWindowProperties().id;
    try {
      const owner = await this.findOwner(request.owner);
      const main = context.windowStage.getMainWindowSync();
      const parent = (owner ?? main).getWindowProperties();
      const place: Placement = {
        win: win, owner: owner ? parent.id : 0, apart: this.apart.delete(request.token),
        width: request.width, height: request.height, center: request.center, last: Promise.resolve()
      };
      const area = this.area(main);
      const wanted = placeWindow(place, parent.windowRect, area);
      await win.resize(wanted.width, wanted.height);
      if (request.center) {
        await this.move(win, wanted.left, wanted.top);
        place.asked = wanted;
      }
      this.open.set(id, win);
      this.places.set(id, place);
      win.on('windowEvent', (event: window.WindowEventType) => {
        if (event === window.WindowEventType.WINDOW_DESTROYED) {
          this.open.delete(id);
          this.created.delete(request.token);
          for (const follower of this.followers(id)) this.places.get(follower)?.win.destroyWindow().catch(() => {});
          this.places.delete(id);
          this.hidden.delete(id);
          mxuiBlocks.close(id);
          mxuiHost.destroyWindow(id);
          this.abandon(request.token);
        }
      });
      const storage = new LocalStorage();
      storage.setOrCreate('window', win);
      storage.setOrCreate('token', request.token);
      await win.loadContentByName('MxuiWindow', storage);
      if (!this.hidden.has(id)) await win.showWindow();
      // The device may have been folded in the meantime.
      const later = this.area(main);
      if (area && later && !sameRect(area, later)) this.arrange(main);
    } catch (e) {
      this.open.delete(id);
      this.places.delete(id);
      await win.destroyWindow();
      throw e as Error;
    }
  }

  private async focus(id: number, context: common.UIAbilityContext): Promise<void> {
    const main = context.windowStage.getMainWindowSync();
    // The user may have minimized a sub-window; only a visible one takes the focus.
    await this.open.get(id)?.showWindow();
    const target = this.open.get(id) ?? (id === main.getWindowProperties().id ? main : undefined);
    if (target?.isFocused()) return;
    const focused = Array.from(this.open.values()).find((item: window.Window) => item.isFocused())
      ?? (main.isFocused() ? main : undefined);
    const source = focused?.getWindowProperties().id;
    if (source !== undefined && source !== id) {
      await window.shiftAppWindowFocus(source, id);
    }
  }

  handle(kind: string, payload: string, context: common.UIAbilityContext): number {
    const report = (e: Error): void => {
      hilog.warn(0x0002, TAG, '%{public}s failed: %{public}s', kind, JSON.stringify(e));
    };
    if (kind === 'windowOpen') {
      const request: OpenRequest = JSON.parse(payload) as OpenRequest;
      this.create(request, context).catch((e: Error) => {
        report(e);
        this.apart.delete(request.token);
        this.created.delete(request.token);
        this.abandon(request.token);
      });
      return 0;
    }
    const comma = payload.indexOf(',');
    const id = Number(comma < 0 ? payload : payload.substring(0, comma));
    const value = comma < 0 ? '' : payload.substring(comma + 1);
    if (kind === 'windowBlock') {
      mxuiBlocks.set(id, value === '1');
      return 0;
    }
    if (kind === 'windowFocus') {
      this.focus(id, context).catch(report);
      return 0;
    }
    if (kind === 'windowClose') {
      const target = this.open.get(id);
      if (target) {
        target.destroyWindow().catch(report);
        return 0;
      }
      try {
        const main = context.windowStage.getMainWindowSync();
        if (id > 0 && id === main.getWindowProperties().id) {
          context.terminateSelf().catch(report);
          return 0;
        }
      } catch (e) {
        report(e as Error);
      }
      return -1;
    }
    const win = this.open.get(id);
    if (!win) return -1;
    switch (kind) {
      case 'windowShow':
        this.hidden.delete(id);
        win.showWindow().then(() => this.showFollowers(id))
          .then(() => this.arrange(context.windowStage.getMainWindowSync())).catch(report);
        return 0;
      case 'windowHide':
        this.hidden.add(id);
        this.hideFollowers(id);
        win.minimize().catch(report);
        return 0;
      case 'windowTitle': win.setWindowTitle(value).catch(report); return 0;
      case 'windowResize': {
        const size = value.split(',').map((part: string) => Number(part));
        const place = this.places.get(id);
        if (place) {
          place.width = size[0];
          place.height = size[1];
          place.asked = undefined;
        }
        win.resize(size[0], size[1]).catch(report);
        return 0;
      }
    }
    return -1;
  }
}

@Entry({ routeName: 'MxuiWindow' })
@Component
struct MxuiWindowPage {
  private content: NodeContent = new NodeContent();
  private win: window.Window | undefined = undefined;
  private windowId: number = 0;
  private readonly fold: MxuiFold = new MxuiFold();
  @State webSlots: WebSlot[] = [];
  @State pastePrompt: PastePrompt | undefined = undefined;
  @State blocked: boolean = false;
  @StorageProp('mxuiNativeMode') @Watch('applyBackground') nativeMode: ThemeColorMode = ThemeColorMode.SYSTEM;
  @StorageProp('mxuiColorMode') @Watch('applyBackground') colorMode: number = 1;

  private windowBackground(): string {
    return themeBackground(this.nativeMode === ThemeColorMode.SYSTEM ? this.colorMode === 0 :
      this.nativeMode === ThemeColorMode.DARK);
  }

  // Shows beside the content while the window changes its size.
  private applyBackground(): void {
    try { this.win?.setWindowBackgroundColor(this.windowBackground()); } catch (_) {}
  }

  private readonly onSize = (size: window.Size): void => {
    mxuiHost.updateWindowSize(size.width, size.height, display.getDefaultDisplaySync().densityPixels, this.windowId);
    this.fold.update();
    this.onArea();
  };

  private readonly onArea = (): void => {
    if (this.win) readAvoidArea(this.win, this.windowId);
  };

  private readonly onEvent = (event: window.WindowEventType): void => {
    if (event === window.WindowEventType.WINDOW_ACTIVE || event === window.WindowEventType.WINDOW_INACTIVE) {
      mxuiHost.updateFocus(event === window.WindowEventType.WINDOW_ACTIVE, this.windowId);
      if (event === window.WindowEventType.WINDOW_ACTIVE) this.fold.update();
      if (event === window.WindowEventType.WINDOW_INACTIVE) mxuiPaste.leave(this.windowId);
    }
  };

  aboutToAppear(): void {
    const storage = this.getUIContext().getSharedLocalStorage();
    const win = storage?.get<window.Window>('window');
    const token = storage?.get<number>('token');
    if (!win || token === undefined) return;
    this.win = win;
    const properties = win.getWindowProperties();
    this.windowId = properties.id;
    this.applyBackground();
    // Managed code can close the window while the system still opens it.
    if (!mxuiHost.attachWindow(this.content, properties.windowRect.width, properties.windowRect.height,
      display.getDefaultDisplaySync().densityPixels, this.windowId, token)) {
      win.destroyWindow().catch(() => {});
      return;
    }
    mxuiWebs.open(this.windowId, (slots: WebSlot[]) => { this.webSlots = slots; });
    mxuiPaste.open(this.windowId, (prompt: PastePrompt | undefined) => { this.pastePrompt = prompt; });
    mxuiBlocks.open(this.windowId, (blocked: boolean) => { this.blocked = blocked; });
    win.on('windowSizeChange', this.onSize);
    win.on('avoidAreaChange', this.onArea);
    win.on('windowEvent', this.onEvent);
    this.fold.start(win, this.windowId);
    try {
      // Returning true keeps the window.
      win.on('subWindowClose', () => !mxuiHost.closeRequested(this.windowId));
    } catch (_) {}
    this.onArea();
    try { this.getUIContext().setKeyboardAvoidMode(KeyboardAvoidMode.RESIZE); } catch (_) {}
    mxuiHost.updateFocus(win.isFocused(), this.windowId);
  }

  aboutToDisappear(): void {
    this.fold.stop();
    if (this.windowId) {
      mxuiWebs.close(this.windowId);
      mxuiPaste.close(this.windowId);
      mxuiBlocks.close(this.windowId);
    }
  }

  onBackPress(): boolean {
    return mxuiHost.backPressed(this.windowId);
  }

  build() {
    Stack({ alignContent: Alignment.TopStart }) {
      WithTheme({ colorMode: this.nativeMode }) {
        ContentSlot(this.content)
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
      mxuiPaste.resize(this.windowId, Number(size.width), Number(size.height));
    })
    .width('100%')
    .height('100%')
    .backgroundColor(this.windowBackground())
    .onDragEnter((event: DragEvent) => {
      mxuiHost.routeDrop(0, event.getWindowX(), event.getWindowY(), '', '', '', dragKeys(event), this.windowId);
    })
    .onDragMove((event: DragEvent) => {
      mxuiHost.routeDrop(1, event.getWindowX(), event.getWindowY(), '', '', '', dragKeys(event), this.windowId);
    })
    .onDragLeave(() => { mxuiHost.routeDrop(2, 0, 0, '', '', '', 0, this.windowId); })
    .onDrop((event: DragEvent) => { receiveDrop(event, this.windowId); })
  }
}
