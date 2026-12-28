import { dotnet } from '../_framework/dotnet.js';

// 浏览器端没有命令行参数，用环境变量 + query 把启动选项传给 Core。
const options = new URLSearchParams(location.search);
const gpu = options.get('gpu') === '1';
if (gpu) dotnet.withEnvironmentVariable('MXUI_GALLERY_GPU', '1');

// 窄屏（手机浏览器）默认收起侧栏；?compact=0 可以强制展开作对照。
const narrow = window.matchMedia('(max-width: 720px)').matches;
const compact = options.has('compact') ? options.get('compact') === '1' : narrow;
dotnet.withEnvironmentVariable('MXUI_GALLERY_COMPACT', compact ? '1' : '0');

await dotnet.run();
