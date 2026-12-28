import { dotnet } from './_framework/dotnet.js';

const compact = window.matchMedia('(max-width: 720px)').matches;
dotnet.withEnvironmentVariable('MXUI_GALLERY_COMPACT', compact ? '1' : '0');
await dotnet.run();
