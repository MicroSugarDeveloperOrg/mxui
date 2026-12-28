import mxuiHost from 'libmxui_sample_host.so';

/** Which windows a dialog blocks, by system window id. A page can appear after its window was blocked. */
class MxuiBlocks {
  private blocked: Set<number> = new Set();
  private pages: Map<number, (blocked: boolean) => void> = new Map();

  open(id: number, changed: (blocked: boolean) => void): void {
    this.pages.set(id, changed);
    changed(this.blocked.has(id));
  }

  close(id: number): void {
    this.pages.delete(id);
    this.blocked.delete(id);
  }

  set(id: number, blocked: boolean): void {
    if (blocked) {
      this.blocked.add(id);
    } else {
      this.blocked.delete(id);
    }
    this.pages.get(id)?.(blocked);
  }
}

export const mxuiBlocks: MxuiBlocks = new MxuiBlocks();

/** Covers a blocked window: takes touches, the mouse, the wheel and drags, and brings the dialog to the front. */
@Component
export struct MxuiBlockLayer {
  windowId: number = 0;

  build() {
    Column()
      .width('100%')
      .height('100%')
      .backgroundColor(Color.Transparent)
      .hitTestBehavior(HitTestMode.Block)
      .accessibilityLevel('no')
      .focusable(false)
      .onTouch((event: TouchEvent) => {
        event.stopPropagation();
        if (event.type === TouchType.Down) mxuiHost.blockedInput(this.windowId);
      })
      .onMouse((event: MouseEvent) => {
        event.stopPropagation();
        // The left button also arrives as a touch.
        if (event.action === MouseAction.Press && event.button !== MouseButton.Left) mxuiHost.blockedInput(this.windowId);
      })
  }
}
