import mxuiSample from 'libmxui_sample_host.so';
import { MxuiHost } from '../mxui/MxuiHost';

@Entry
@Component
struct Index {
  onBackPress(): boolean {
    return mxuiSample.backPressed();
  }

  build() {
    Stack() {
      MxuiHost()
    }
    .width('100%')
    .height('100%')
  }
}
