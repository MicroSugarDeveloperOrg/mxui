// Managed by Mxui.Sdk. Do not edit.
import { common } from '@kit.AbilityKit';

/** Optional HarmonyOS bridge extension handler. Return -1 when the command belongs to another owner. */
export interface MxuiServiceExtension {
  handle(kind: string, requestId: number, payload: string, context: common.UIAbilityContext): number;
}
