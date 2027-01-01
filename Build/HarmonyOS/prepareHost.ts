import * as fs from 'fs';
import * as path from 'path';

interface ExtensionManifest {
  files?: string[];
}

// ArkTS pages must live inside the HAP module. Keep unchanged files stable for incremental builds.
export function prepareHost(entry: string): void {
  const source = path.resolve(__dirname, '../../Source/Shared/ProjectHarmonyOSHostShared/ArkTS');
  const extensionsRoot = path.resolve(__dirname, '../../extensions');
  const main = path.join(entry, 'src/main');
  const ets = path.join(main, 'ets/mxui');
  fs.mkdirSync(ets, { recursive: true });

  function write(file: string, content: string): void {
    fs.mkdirSync(path.dirname(file), { recursive: true });
    if (!fs.existsSync(file) || fs.readFileSync(file, 'utf8') !== content) {
      fs.writeFileSync(file, content);
    }
  }

  for (const name of fs.readdirSync(source).filter((file: string) => file.endsWith('.ets'))) {
    if (name === 'MxuiServiceRegistry.ets') continue;
    write(path.join(ets, name), fs.readFileSync(path.join(source, name), 'utf8'));
  }

  // Always write MxuiServiceRegistry.ets (generated if present, otherwise the empty default).
  const generatedRegistry = path.join(extensionsRoot, 'MxuiServiceRegistry.ets');
  const defaultRegistry = path.join(source, 'MxuiServiceRegistry.ets');
  const registrySource = fs.existsSync(generatedRegistry) ? generatedRegistry : defaultRegistry;
  if (fs.existsSync(registrySource)) {
    write(path.join(ets, 'MxuiServiceRegistry.ets'), fs.readFileSync(registrySource, 'utf8'));
  }

  // Sync extension ArkTS files and prune stale files removed from references.
  const etsExtRoot = path.join(ets, 'extensions');
  const manifestPath = path.join(extensionsRoot, 'manifest.json');
  const expected = new Set<string>();
  if (fs.existsSync(manifestPath)) {
    const manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8')) as ExtensionManifest;
    for (const rel of manifest.files ?? []) {
      const normalized = rel.replace(/\\/g, '/');
      const src = path.join(extensionsRoot, 'arkts', normalized);
      const dst = path.join(etsExtRoot, normalized);
      if (fs.existsSync(src)) {
        expected.add(path.resolve(dst));
        write(dst, fs.readFileSync(src, 'utf8'));
      }
    }
  }

  function prune(dir: string): void {
    if (!fs.existsSync(dir)) return;
    for (const item of fs.readdirSync(dir)) {
      const full = path.join(dir, item);
      const stat = fs.statSync(full);
      if (stat.isDirectory()) {
        prune(full);
        if (fs.readdirSync(full).length === 0) fs.rmdirSync(full);
      } else if (!expected.has(path.resolve(full))) {
        fs.unlinkSync(full);
      }
    }
  }

  if (fs.existsSync(etsExtRoot)) {
    prune(etsExtRoot);
    if (expected.size === 0 && fs.existsSync(etsExtRoot) && fs.readdirSync(etsExtRoot).length === 0) {
      fs.rmdirSync(etsExtRoot);
    }
  }

  write(path.join(main, 'cpp/types/libmxui_sample_host/generated.d.ts'),
    fs.readFileSync(path.join(source, 'index.d.ts'), 'utf8'));
}
