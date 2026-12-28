import { common, Configuration, ConfigurationConstant, systemConfiguration } from '@kit.AbilityKit';
import deviceInfo from '@ohos.deviceInfo';
import { hilog } from '@kit.PerformanceAnalysisKit';
import mxuiSample from 'libmxui_sample_host.so';

import { TAG } from '../Options';

// Tells managed code that a mode is the one of the system itself (ApplicationColorMode.OfTheSystem).
const OF_THE_SYSTEM = 2;

/**
 * The color mode between the system and managed code, which decides what a report means: with a mode of its own the
 * application is told that mode, not the one of the system.
 *
 * Without any resource under resources/dark the system draws its parts light while the application follows the system.
 * That is a rule of the system; the application has to bring such a resource.
 */
class MxuiColorMode {
  private config: Configuration | undefined = undefined;
  private listener: systemConfiguration.UpdatedCallback | undefined = undefined;

  /** Reports the configuration that the application has now. */
  push(config: Configuration | undefined): void {
    this.config = config;
    const mode = config?.colorMode === ConfigurationConstant.ColorMode.COLOR_MODE_DARK ? 0 : 1;
    AppStorage.setOrCreate('mxuiColorMode', mode);
    this.send(mode);
    hilog.info(0x0002, TAG, 'pushConfig mode=%{public}d fontScale=%{public}s lang=%{public}s',
      mode, (config?.fontSizeScale ?? 1.0).toFixed(2), config?.language ?? '');
  }

  private send(mode: number): void {
    mxuiSample.updateConfig(mode, this.config?.fontSizeScale ?? 1.0, this.config?.language ?? '');
  }

  /** Older systems do not say how their own mode changes while the application has one. */
  watch(context: common.UIAbilityContext): void {
    if (deviceInfo.sdkApiVersion < 24) return;
    try {
      this.listener = {
        onColorModeUpdated: (mode: ConfigurationConstant.ColorMode): void => {
          if (mode !== ConfigurationConstant.ColorMode.COLOR_MODE_NOT_SET) this.send(mode + OF_THE_SYSTEM);
        }
      };
      context.getApplicationContext().onSystemConfigurationUpdated(this.listener);
    } catch (e) {
      this.listener = undefined;
      hilog.warn(0x0002, TAG, 'onSystemConfigurationUpdated failed: %{public}s', JSON.stringify(e));
    }
  }

  unwatch(context: common.UIAbilityContext): void {
    if (!this.listener) return;
    try {
      context.getApplicationContext().offSystemConfigurationUpdated(this.listener);
    } catch (_) {}
    this.listener = undefined;
  }

  /** Reports before it returns, so managed code can send the next command from here. */
  set(mode: number, context: common.UIAbilityContext): number {
    try {
      context.getApplicationContext().setColorMode(mode as ConfigurationConstant.ColorMode);
    } catch (e) {
      hilog.warn(0x0002, TAG, 'setColorMode failed: %{public}s', JSON.stringify(e));
      return -1;
    }
    this.push(context.config);
    return 0;
  }
}

export const mxuiColorMode: MxuiColorMode = new MxuiColorMode();
