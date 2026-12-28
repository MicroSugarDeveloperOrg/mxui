import { UIAbility, AbilityConstant, Want, Configuration } from '@kit.AbilityKit';
import { display, window } from '@kit.ArkUI';
import { hilog } from '@kit.PerformanceAnalysisKit';
import mxuiSample from 'libmxui_sample_host.so';

import { TAG } from '../Options';
import { mxuiColorMode } from './MxuiColorMode';

export default class MxuiAbility extends UIAbility {
  onCreate(_want: Want, _launchParam: AbilityConstant.LaunchParam): void {
    const rc: number = mxuiSample.bootstrap(this.context.tempDir, this.context.filesDir,
      this.context.resourceManager);
    hilog.info(0x0002, TAG, 'mxuiSample.bootstrap rc=%{public}d', rc);
    mxuiColorMode.push(this.context.config);
    mxuiColorMode.watch(this.context);
  }

  onConfigurationUpdate(newConfig: Configuration): void {
    mxuiColorMode.push(newConfig);
  }

  onForeground(): void {
    mxuiSample.foreground();
    try {
      const main = this.context.windowStage.getMainWindowSync();
      const rect = main.getWindowProperties().windowRect;
      mxuiSample.updateWindowSize(rect.width, rect.height, display.getDefaultDisplaySync().densityPixels);
      mxuiSample.updateFocus(main.isFocused());
    } catch (e) {
      // A newly created stage also publishes its initial metrics and focus when its page attaches.
      hilog.warn(0x0002, TAG, 'Window not ready: %{public}s', JSON.stringify(e));
    }
  }

  onBackground(): void {
    mxuiSample.background();
  }

  onWindowStageDestroy(): void {
    mxuiSample.destroyStage();
  }

  onDestroy(): void {
    mxuiColorMode.unwatch(this.context);
    mxuiSample.destroyAbility();
  }

  onWindowStageCreate(windowStage: window.WindowStage): void {
    windowStage.loadContent('pages/Index', (err) => {
      if (err.code) {
        hilog.error(0x0002, TAG, 'loadContent failed: %{public}s', JSON.stringify(err));
      }
    });
  }
}
