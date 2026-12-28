import { UIContext } from '@kit.ArkUI';
import { webview } from '@kit.ArkWeb';
import { image } from '@kit.ImageKit';
import { util } from '@kit.ArkTS';
import { hilog } from '@kit.PerformanceAnalysisKit';
import mxuiHost from 'libmxui_sample_host.so';

import { TAG } from '../Options';

interface WebHtmlPayload {
  html?: string;
  baseUrl?: string;
}

/** The managed side does not know the window of this view yet. */
const NO_WINDOW: number = -1;

/**
 * ArkWeb reports a page loaded from HTML as a data URI that holds the whole document, also when
 * history returns to it. Remembers the address of each such page.
 */
class InlinePages {
  // The engine keeps at most this many history entries.
  private static readonly LIMIT: number = 50;
  private addresses: Map<string, string> = new Map();
  private base: string = '';
  private loading: boolean = false;

  /** The next unknown document belongs to this address. Empty for a data URI the application loads itself. */
  expect(base: string): void {
    this.base = base;
    this.loading = true;
  }

  address(url: string, begin: boolean): string {
    if (!url.startsWith('data:text/html')) return url;
    let known = this.addresses.get(url);
    // The same document can be loaded again with another address.
    if (known === undefined || (begin && this.loading)) known = this.base || url;
    if (begin) this.loading = false;
    this.addresses.delete(url);
    this.addresses.set(url, known);
    if (this.addresses.size > InlinePages.LIMIT) this.addresses.delete(this.addresses.keys().next().value as string);
    return known;
  }
}

@Observed
export class WebSlot {
  tag: string;
  /** Zero is the main window. */
  windowId: number;
  controller: webview.WebviewController = new webview.WebviewController();
  context: UIContext | undefined = undefined;
  ready: boolean = false;
  readonly inline: InlinePages = new InlinePages();
  failed: boolean = false;
  x: number = 0;
  y: number = 0;
  width: number = 0;
  height: number = 0;
  /** The part of the page that shows; the whole page until the first clip arrives. */
  clipX: number = 0;
  clipY: number = 0;
  clipWidth: number = 0;
  clipHeight: number = 0;
  clipped: boolean = false;
  background: string = '#FFFFFFFF';
  private html: WebHtmlPayload | undefined = undefined;
  private url: string = '';

  constructor(tag: string, windowId: number) {
    this.tag = tag;
    this.windowId = windowId;
  }

  loadUrl(url: string): void {
    this.html = undefined;
    this.url = url;
    if (url.startsWith('data:')) this.inline.expect('');
    this.controller.loadUrl(url);
  }

  loadHtml(request: WebHtmlPayload): void {
    this.html = request;
    this.url = '';
    const html = request.html ?? '';
    const doc = /<html[\s>]/i.test(html) ? html :
      `<!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head><body style="margin:0">${html}</body></html>`;
    this.inline.expect(request.baseUrl || 'about:blank');
    this.controller.loadData(doc, 'text/html', 'UTF-8', request.baseUrl, request.baseUrl);
  }

  /** A web component cannot change its window. The copy loads the same page in a new one. */
  moveTo(windowId: number): WebSlot {
    const next = new WebSlot(this.tag, windowId);
    next.x = this.x;
    next.y = this.y;
    next.width = this.width;
    next.height = this.height;
    next.clipX = this.clipX;
    next.clipY = this.clipY;
    next.clipWidth = this.clipWidth;
    next.clipHeight = this.clipHeight;
    next.clipped = this.clipped;
    next.background = this.background;
    next.html = this.html;
    next.url = this.url;
    if (this.ready) {
      try {
        const current = this.controller.getUrl();
        if (current && !current.startsWith('data:') && current !== (this.html?.baseUrl || 'about:blank')) {
          next.url = current;
          next.html = undefined;
        }
      } catch (_) {}
    }
    return next;
  }

  hasPage(): boolean {
    return this.html !== undefined || this.url !== '';
  }

  restore(): void {
    if (this.html) {
      this.loadHtml(this.html);
    } else if (this.url) {
      this.loadUrl(this.url);
    }
  }
}

/** Every web view of the application. The page of a window shows the ones that belong to it. */
class MxuiWebs {
  private slots: WebSlot[] = [];
  private pages: Map<number, (slots: WebSlot[]) => void> = new Map();

  private publish(windowId: number): void {
    const page = this.pages.get(windowId);
    if (page) page(this.slots.filter((slot: WebSlot) => slot.windowId === windowId));
  }

  open(windowId: number, page: (slots: WebSlot[]) => void): void {
    this.pages.set(windowId, page);
    this.publish(windowId);
  }

  close(windowId: number): void {
    this.pages.delete(windowId);
    this.slots = this.slots.map((slot: WebSlot) => slot.windowId === windowId && slot.ready ? slot.moveTo(windowId) : slot);
  }

  handle(kind: string, tag: string, requestId: number, payload: string): number {
    if (kind === 'webAttach') {
      const id = Number(payload);
      if (!Number.isInteger(id)) return -1;
      this.slots.push(new WebSlot(tag, id));
      this.publish(id);
      return 0;
    }
    const index = this.slots.findIndex((entry: WebSlot) => entry.tag === tag);
    if (index < 0) return -1;
    const slot = this.slots[index];
    if (kind === 'webDetach') {
      this.slots.splice(index, 1);
      this.publish(slot.windowId);
      return 0;
    }
    if (kind === 'webWindow') {
      const id = Number(payload);
      if (!Number.isInteger(id)) return -1;
      if (id === slot.windowId) return 0;
      if (slot.windowId === NO_WINDOW) {
        slot.windowId = id;
      } else {
        this.slots[index] = slot.moveTo(id);
        this.publish(slot.windowId);
      }
      this.publish(id);
      return 0;
    }
    if (kind === 'webBackground') {
      slot.background = payload;
      return 0;
    }
    if (kind === 'webSetBounds' || kind === 'webSetClip') {
      const parts = payload.split(',').map((part: string) => Number(part));
      if (parts.length !== 4 || !parts.every((part: number) => Number.isFinite(part))) return -1;
      if (kind === 'webSetClip' || !slot.clipped) {
        slot.clipX = parts[0];
        slot.clipY = parts[1];
        slot.clipWidth = Math.max(0, parts[2]);
        slot.clipHeight = Math.max(0, parts[3]);
      }
      if (kind === 'webSetClip') {
        slot.clipped = true;
        return 0;
      }
      slot.x = parts[0];
      slot.y = parts[1];
      slot.width = Math.max(0, parts[2]);
      slot.height = Math.max(0, parts[3]);
      return 0;
    }
    if (!slot.ready) return -1;
    if (kind === 'webLoadUrl') {
      slot.loadUrl(payload);
      return 0;
    }
    if (kind === 'webLoadHtml') {
      slot.loadHtml(JSON.parse(payload) as WebHtmlPayload);
      return 0;
    }
    if (kind === 'webGoBack') {
      if (slot.controller.accessBackward()) {
        slot.controller.backward();
      }
      return 0;
    }
    if (kind === 'webGoForward') {
      if (slot.controller.accessForward()) {
        slot.controller.forward();
      }
      return 0;
    }
    if (kind === 'webReload') {
      slot.controller.refresh();
      return 0;
    }
    if (kind === 'webStop') {
      slot.controller.stop();
      return 0;
    }
    if (kind === 'webEvalJs') {
      slot.controller.runJavaScript(payload).then((result: string) => {
        mxuiHost.resolveAsyncResult(requestId, 0, result ?? 'null');
      }).catch((err: Error) => {
        hilog.warn(0x0002, TAG, 'runJavaScript err=%{public}s', JSON.stringify(err));
        mxuiHost.resolveAsyncResult(requestId, -1, '');
      });
      return 0;
    }
    if (kind === 'webSnapshot') {
      const context = slot.context;
      if (slot.width <= 0 || slot.height <= 0 || !context) {
        mxuiHost.resolveAsyncResult(requestId, -1, '');
        return 0;
      }
      context.getComponentSnapshot().get(slot.tag, async (err: Error, pixelMap: image.PixelMap) => {
        if (err || !pixelMap) {
          hilog.warn(0x0002, TAG, 'componentSnapshot err=%{public}s', JSON.stringify(err));
          mxuiHost.resolveAsyncResult(requestId, -1, '');
          return;
        }
        const packer = image.createImagePacker();
        try {
          const buf: ArrayBuffer = await packer.packing(pixelMap, { format: 'image/png', quality: 100 });
          const helper = new util.Base64Helper();
          const b64 = helper.encodeToStringSync(new Uint8Array(buf));
          hilog.info(0x0002, TAG, 'webSnapshot ok bytes=%{public}d', buf.byteLength);
          mxuiHost.resolveAsyncResult(requestId, 0, b64);
        } catch (e) {
          hilog.warn(0x0002, TAG, 'webSnapshot pack err=%{public}s', JSON.stringify(e));
          mxuiHost.resolveAsyncResult(requestId, -1, '');
        } finally {
          packer.release();
          pixelMap.release();
        }
      });
      return 0;
    }
    return -1;
  }
}

export const mxuiWebs: MxuiWebs = new MxuiWebs();

@Component
export struct MxuiWebSurface {
  @ObjectLink slot: WebSlot;

  aboutToAppear(): void {
    this.slot.context = this.getUIContext();
  }

  private pushWebHistory(): void {
    if (!this.slot.ready) {
      return;
    }
    try {
      const b = this.slot.controller.accessBackward() ? '1' : '0';
      const f = this.slot.controller.accessForward() ? '1' : '0';
      mxuiHost.notifyWebEvent(this.slot.tag, 'history', `${b}|${f}`);
    } catch (_e) {
      // Ignore transient controller state errors.
    }
  }

  build() {
    // The page lies above the drawn content, so it is cut and hidden here with the place it belongs to.
    Stack({ alignContent: Alignment.TopStart }) {
      Web({ src: '', controller: this.slot.controller })
        .id(this.slot.tag)
        .javaScriptAccess(true)
        .domStorageAccess(true)
        .fileAccess(false)
        .position({ x: this.slot.x - this.slot.clipX, y: this.slot.y - this.slot.clipY })
        .width(this.slot.width)
        .height(this.slot.height)
        .backgroundColor(this.slot.background)
        .onErrorReceive((event) => {
          if (event && !event.request.isMainFrame()) return;
          this.slot.failed = true;
          const info = event?.error?.getErrorInfo() ?? 'unknown';
          hilog.warn(0x0002, TAG, 'Web error: %{public}s', info);
          mxuiHost.notifyWebEvent(this.slot.tag, 'error', info);
        })
        .onControllerAttached(() => {
          if (!this.slot.ready) {
            // A new view gets its first page from managed code when it reports that it is ready.
            const moved = this.slot.hasPage();
            this.slot.ready = true;
            mxuiHost.notifyWebEvent(this.slot.tag, 'initialized', '');
            if (moved) this.slot.restore();
          }
        })
        .onPageBegin((event) => {
          this.slot.failed = false;
          const u = this.slot.inline.address(event?.url ?? '', true);
          mxuiHost.notifyWebEvent(this.slot.tag, 'started', u);
          this.pushWebHistory();
        })
        .onPageEnd((event) => {
          if (this.slot.failed) return;
          const u = this.slot.inline.address(event?.url ?? '', false);
          mxuiHost.notifyWebEvent(this.slot.tag, 'finished', u);
          this.pushWebHistory();
        })
        .onTitleReceive((event) => {
          const t = event?.title ?? '';
          mxuiHost.notifyWebEvent(this.slot.tag, 'title', t);
        })
        .onProgressChange((event) => {
          const p = event?.newProgress ?? 0;
          mxuiHost.notifyWebEvent(this.slot.tag, 'progress', String(p));
        })
    }
    .position({ x: this.slot.clipX, y: this.slot.clipY })
    .width(this.slot.clipWidth)
    .height(this.slot.clipHeight)
    .clip(true)
    .visibility(!this.slot.clipped || (this.slot.clipWidth > 0 && this.slot.clipHeight > 0) ? Visibility.Visible : Visibility.Hidden)
  }
}
