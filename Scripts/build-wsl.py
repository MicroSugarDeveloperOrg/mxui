#!/usr/bin/env python3
"""
WSL 下构建 mxui 的辅助脚本。

WSL 下 NuGet 会把全局包目录解析成 Windows 路径（C:\\Users\\xxx\\.nuget\\packages），
而那个路径在 Linux 上不存在，导致 build 阶段 ResolvePackageAssets 找不到包。

关键修复（已写入项目根目录 NuGet.Config）：
  <config><add key="globalPackagesFolder" value="/root/.nuget/packages" /></config>
这是唯一可靠的方式——NUGET_PACKAGES 环境变量和 RestorePackagesPath MSBuild 属性
对 build 阶段内部触发的资产重算不生效，只有 NuGet.Config 里的 globalPackagesFolder 生效。

本脚本还做了：
  - 设置 NUGET_PACKAGES=/root/.nuget/packages（给 restore 阶段用）
  - 设置 MSBUILDDISABLENODEREUSE=1（避免 MSBuild 节点复用导致状态过期）
  - 清理残留的 project.assets.json / project.nuget.cache（避免 No-Op restore）

用法：
  python3 build-wsl.py <project.csproj> [--restore] [--run]

示例：
  python3 build-wsl.py Source/Samples/Sample/Sample.GTK4/Sample.GTK4.csproj --run
  python3 build-wsl.py Source/Samples/Sample/Sample.GTK/Sample.GTK.csproj
"""
import subprocess
import sys
import os
import glob

REPO = '/mnt/d/Source/MicroSugar/mxui'
NUGET = '/root/.nuget/packages'


def clean_caches():
    """删除残留的 NuGet 缓存文件，强制下次 restore 重新生成 project.assets.json。"""
    base = os.path.join(REPO, '.vs')
    count = 0
    for root, dirs, files in os.walk(base):
        for f in files:
            if f in ('project.assets.json', 'project.nuget.cache'):
                os.remove(os.path.join(root, f))
                count += 1
    print(f'[clean] 已删除 {count} 个 NuGet 缓存文件')


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)

    project = sys.argv[1]
    do_restore = '--restore' in sys.argv
    do_run = '--run' in sys.argv

    env = os.environ.copy()
    env['NUGET_PACKAGES'] = NUGET
    # WSL 下 MSBuild 节点复用会导致 NuGetPackageRoot 等属性状态过期，
    # 使 ResolvePackageAssets 读到错误的包路径。禁用节点复用可避免。
    env['MSBUILDDISABLENODEREUSE'] = '1' 

    # 清理缓存（必做：否则 restore 可能 No-Op，project.assets.json 保留旧的 Windows 路径）
    clean_caches()

    # 还原（--force 强制重算；NUGET_PACKAGES 环境变量 + Directory.Build.props
    # 中的 RestorePackagesPath/NuGetPackageRoot 确保 project.assets.json 写入本机路径）
    print(f'[restore] {project}')
    r = subprocess.run(
        ['dotnet', 'restore', project, '--force'],
        cwd=REPO, env=env,
    )
    if r.returncode != 0:
        sys.exit(r.returncode)

    # 构建（不传 /p:RestorePackagesPath，让 Directory.Build.props 生效）
    print(f'[build] {project}')
    r = subprocess.run(
        ['dotnet', 'build', project, '--no-restore'],
        cwd=REPO, env=env,
    )
    if r.returncode != 0:
        sys.exit(r.returncode)

    # 运行
    if do_run:
        dll = subprocess.check_output(
            ['dotnet', 'msbuild', project, '-nologo', '-getProperty:TargetPath'],
            cwd=REPO, env=env, text=True,
        ).strip()
        if not os.path.isfile(dll):
            sys.exit(f'[run] 找不到目标 {dll}')
        print(f'[run] {dll}')
        r = subprocess.run(['dotnet', dll], cwd=os.path.dirname(dll), env=env)
        sys.exit(r.returncode)


if __name__ == '__main__':
    main()
