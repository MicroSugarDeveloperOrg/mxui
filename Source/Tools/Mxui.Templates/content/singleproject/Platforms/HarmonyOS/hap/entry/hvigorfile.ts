import { hapTasks } from '@ohos/hvigor-ohos-plugin';

import { prepareHost } from '../mxui/Build/HarmonyOS/prepareHost';

// The SDK build creates ../mxui; build the .NET project once before opening DevEco Studio.
prepareHost(__dirname);

export default {
  system: hapTasks,
  plugins: []
}
