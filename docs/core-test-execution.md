# 运行 Core 契约测试

用 `Scripts/run-core-tests.ps1` 分片运行 Core 契约测试。需要 PowerShell 7.2 或更新版本，在已构建的同一检出中运行，默认使用 Release。

```powershell
dotnet build Source/Tests/Core.ContractTests/Core.ContractTests.csproj -c Release
pwsh -NoProfile -File Scripts/run-core-tests.ps1 -ResultsDirectory TestResults/core-tests
```

## 怎样分片

脚本从已有程序集发现用例，以类全名的 SHA-256 将功能用例分给独立进程。默认最多同时运行逻辑处理器数的一半，可用 `-Shards` 指定。每个进程内串行。

功能分片全部退出后，另起一个串行进程执行 `Performance` 类别的性能预算测试。这组测试运行期间，避免并行编译或其他有负载的测试。

在 Windows 上，性能预算测试的宿主会保存、关闭并恢复进程执行速度节流，退出前通过 `GetProcessInformation` 回读原始状态，记录到 `performance-power-throttling.log`。预算组摘要中的 `PowerThrottlingRestored` 必须为 `true`，设置、恢复或回读失败均使脚本返回非零。其他平台使用宿主原有执行策略。

## 结果

使用空的结果目录。每片保留 TRX、标准输出和错误日志，`summary.json` 汇总各片耗时与通过、失败、跳过数。

失败、缺失用例和挂起返回非零。`-HangTimeout` 默认为 `5m`，是单用例挂起诊断时限。

## 按历史耗时分片

默认按类名散列分片。传入一次成功运行的 `summary.json`，可以改为按历史耗时分配，让各片负载更均匀。优先复用同一台机器、相同配置的记录。

```powershell
# $results 是存放结果的目录。
pwsh -NoProfile -File Scripts/run-core-tests.ps1 -Shards 8 -ResultsDirectory "$results/hash"
pwsh -NoProfile -File Scripts/run-core-tests.ps1 -Shards 8 -HistorySummary "$results/hash/summary.json" -ResultsDirectory "$results/history"
```

- 摘要中的 `ClassDurationTicks` 以测试类全名为键，值为该类所有功能测试结果的 TRX 耗时之和，单位为 100 ns。数据行逐行累计，跳过项和预算组不计入。
- 带版本号的摘要可直接用作下次历史输入。旧摘要没有类耗时时，先跑一次默认散列来生成记录。
- 已知类按耗时从大到小分到预计负载最低的片。同耗时按类名的序号比较排序，同负载用编号较小的片。新类及无耗时的类沿用类名散列。
- `Seconds` 是整个脚本运行的墙钟时间，`Runs[].Seconds` 是各子进程从启动到退出的墙钟时间，和类耗时的计量不同。
- 两种模式都核对 `MissingMethods`、`UnexpectedMethods`，结果数和方法集合应一致。
- 比较两次历史运行时，使用同一份历史文件。摘要中的 `HistorySha256` 是所用历史文件的 SHA-256，可与 `Get-FileHash -Algorithm SHA256` 的结果对照。
