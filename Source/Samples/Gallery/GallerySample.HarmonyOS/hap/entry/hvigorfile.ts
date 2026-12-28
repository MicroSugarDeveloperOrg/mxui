import { hapTasks } from '@ohos/hvigor-ohos-plugin';

import { prepareHost } from '../../../../../../Build/HarmonyOS/prepareHost';

prepareHost(__dirname);

export default {
  system: hapTasks,
  plugins: []
}
