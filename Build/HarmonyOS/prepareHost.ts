import * as fs from 'fs';
import * as path from 'path';

// ArkTS pages must live inside the HAP module. Keep unchanged files stable for incremental builds.
export function prepareHost(entry: string): void {
  const source = path.resolve(__dirname, '../../Source/Shared/ProjectHarmonyOSHostShared/ArkTS');
  const main = path.join(entry, 'src/main');
  const ets = path.join(main, 'ets/mxui');
  fs.mkdirSync(ets, { recursive: true });

  function write(file: string, content: string): void {
    if (!fs.existsSync(file) || fs.readFileSync(file, 'utf8') !== content) {
      fs.writeFileSync(file, content);
    }
  }

  for (const name of fs.readdirSync(source).filter((file: string) => file.endsWith('.ets'))) {
    write(path.join(ets, name), fs.readFileSync(path.join(source, name), 'utf8'));
  }
  write(path.join(main, 'cpp/types/libmxui_sample_host/generated.d.ts'),
    fs.readFileSync(path.join(source, 'index.d.ts'), 'utf8'));
}
