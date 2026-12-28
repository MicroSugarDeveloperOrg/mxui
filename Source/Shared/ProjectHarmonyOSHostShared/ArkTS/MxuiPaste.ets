/** Where the button goes in the page of a window, in vp. */
export interface PastePrompt {
  x: number;
  y: number;
}

interface PageSize {
  width: number;
  height: number;
}

// Room to keep free for the button, whose size follows the language and the font scale.
const BUTTON_WIDTH = 120;
const BUTTON_HEIGHT = 56;
const MARGIN = 8;
const TIMEOUT = 10000;

type ShowPrompt = (prompt: PastePrompt | undefined) => void;
type Answer = (granted: boolean) => void;

/** Offers the system paste button. A tap on it lets the application read the clipboard for a while. */
export class MxuiPastePrompts {
  private pages: Map<number, ShowPrompt> = new Map();
  private sizes: Map<number, PageSize> = new Map();
  private waiting: Answer[] = [];
  private shown: number = -1;
  private timer: number = 0;

  open(windowId: number, show: ShowPrompt): void {
    this.pages.set(windowId, show);
  }

  close(windowId: number): void {
    this.leave(windowId);
    this.pages.delete(windowId);
    this.sizes.delete(windowId);
  }

  resize(windowId: number, width: number, height: number): void {
    const size: PageSize = { width: width, height: height };
    this.sizes.set(windowId, size);
  }

  /** The window lost the focus. */
  leave(windowId: number): void {
    if (this.shown === windowId) this.finish(false);
  }

  request(anchor: string): Promise<boolean> {
    const parts = anchor.split(',').map((part: string) => Number(part));
    const page = this.pages.get(parts[0]);
    const size = this.sizes.get(parts[0]);
    if (!page || !size || parts.length !== 3 || parts.some((part: number) => !Number.isFinite(part))) {
      return Promise.resolve(false);
    }
    return new Promise<boolean>((resolve: Answer) => {
      this.waiting.push(resolve);
      if (this.shown >= 0) return;
      this.shown = parts[0];
      this.timer = setTimeout(() => { this.finish(false); }, TIMEOUT);
      // Authorization fails when the button leaves the window, so it stays inside.
      const prompt: PastePrompt = {
        x: Math.max(MARGIN, Math.min(parts[1] - BUTTON_WIDTH / 2, size.width - BUTTON_WIDTH - MARGIN)),
        y: Math.max(MARGIN, Math.min(parts[2] - BUTTON_HEIGHT / 2, size.height - BUTTON_HEIGHT - MARGIN))
      };
      page(prompt);
    });
  }

  /** Returns false when no button is showing. */
  finish(granted: boolean): boolean {
    if (this.shown < 0) return false;
    clearTimeout(this.timer);
    const page = this.pages.get(this.shown);
    const answers = this.waiting;
    this.shown = -1;
    this.waiting = [];
    if (page) page(undefined);
    answers.forEach((answer: Answer) => answer(granted));
    return true;
  }
}

export const mxuiPaste: MxuiPastePrompts = new MxuiPastePrompts();

/** Covers the page above everything else: the system refuses a button that something covers. */
@Component
export struct MxuiPasteLayer {
  @Prop prompt: PastePrompt;

  build() {
    Stack({ alignContent: Alignment.TopStart }) {
      Column()
        .width('100%')
        .height('100%')
        .onClick(() => { mxuiPaste.finish(false); })

      // The system checks contrast and opacity, and refuses a cut-off label. Keep the look plain and the size automatic.
      PasteButton({ icon: PasteIconStyle.LINES, text: PasteDescription.PASTE, buttonType: ButtonType.Normal })
        .fontSize('16vp')
        .iconSize(18)
        .fontColor('#FFFFFF')
        .iconColor('#FFFFFF')
        .backgroundColor('#0A59F7')
        .borderRadius(8)
        .padding(12)
        .position({ x: this.prompt.x, y: this.prompt.y })
        .onClick((_event: ClickEvent, result: PasteButtonOnClickResult) => {
          mxuiPaste.finish(result === PasteButtonOnClickResult.SUCCESS);
        })
    }
    .width('100%')
    .height('100%')
  }
}
