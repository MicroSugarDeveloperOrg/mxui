# Backend validation sources

These finite smoke scenarios exercise renderer/device/window ownership explicitly. They belong to tests,
not to ordinary application examples. The existing opt-in CLI/environment validation entry points keep
compiling these sources with their platform host; default sample startup does not invoke them.

Normal samples remain under Source/Samples and are checked for framework-maintenance calls. This directory
does not host normal page constructors or helper wrappers for sample initialization/optimization/disposal.
