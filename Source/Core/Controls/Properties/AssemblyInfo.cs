using System.Runtime.CompilerServices;

// Clipboard 的契约测试需要装配不同 Handler 世界 —— internal 构造对测试工程开放
//（单例性由 Shared 承载，见该类构造函数的注释）。
[assembly: InternalsVisibleTo("Core.ContractTests")]
