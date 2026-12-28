# 导入 glTF 2.0 静态模型

`GltfModel3DLoader` 把 glTF 2.0 模型读成不可变的 `Model3D`／`Scene3DContent`，用于静态模型和基础颜色预览。它在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的 `Mxui.Render3D.Models` 包里，普通 2D 库不引用这个包。

需要节点层级、PBR 材质、骨骼蒙皮或节点动画时，用同一个包里的 `GltfScene3DLoader`，本文不介绍它。

加载器不启动渲染线程、不分配 GPU 资源、不主动读取文件或网络。JSON 使用 `JsonDocument` 解析，不依赖运行时反射。

## 使用

```csharp
var loader = new GltfModel3DLoader(
    bufferResolver: uri => applicationBuffers[uri],
    textureResolver: index => applicationTextures[index],
    allowMaterialApproximation: true); // 明确选择基础颜色预览，不是 PBR。
using var reader = new StringReader(gltfJson);
Model3D model = loader.Load(reader);
session.Content = model.Scene;
// GLB: loader.LoadGlb(stream); reader/stream 均由调用方拥有。
```

- `bufferResolver` 提供外部 buffer 的内容，包括 data URI。加载器复制声明的范围后读取。
- `textureResolver` 按 glTF texture 索引返回已解码、不可变的 RGBA `GpuTextureData`。images 与 samplers 的资源关联由应用负责。
- `allowMaterialApproximation` 见下面的“材质”。

## 支持的内容

- 文件：`.gltf` JSON，以及 GLB 2.0 的 JSON＋BIN。
- 场景：选定的 scene、节点树、matrix 或 TRS。矩阵按 glTF 列向量转换为 System.Numerics 行向量，局部变换在父级之前应用。
- 几何：索引／非索引 TRIANGLES、交错 bufferView、POSITION、NORMAL、TEXCOORD_0、COLOR_0。
- 数据类型：位置和法线为 float32；颜色和 UV 还接受 normalized uint8/uint16；索引接受 uint8/uint16/uint32。
- 缺省值：缺少法线时展开为平面法线，不生成平滑法线。缺少颜色用白色，缺少 UV 用零坐标。UV 保留 top-left 方向。

## 材质

基础颜色、顶点色和 OPAQUE／MASK／BLEND 使用框架的基础 shader 与 CPU 拾取。MASK 的 baseColor alpha 合入顶点 alpha，保持 cutoff 语义。没有纹理的 `KHR_materials_unlit` 材质可直接导入。

普通 PBR 材质或纹理采样必须显式开启 `allowMaterialApproximation`。此时只预览 baseColor，沿用框架的基础纹理采样和双面几何，**不模拟** glTF 的金属度、粗糙度、法线／遮蔽／发光贴图、完整线性色彩管线、sampler 或背面剔除，显示结果与 PBR 渲染不一致。

## 限制

| 项目 | 上限 |
| --- | --- |
| JSON | 4 MiB 字符（GLB 的 JSON 按字节） |
| 原始 buffers 合计 | 32 MiB |
| 解码后的几何＋纹理 | 32 MiB |
| 节点、层数、primitive | 4096 个、64 层、1024 个 |
| 单个 primitive | 250000 个输出顶点、1500000 个索引 |

这些预算不是全流程的峰值内存上限：输入、临时数组与不可变副本可能同时存在。

加载器检查 bufferView、stride、对齐、索引和有限数值，拒绝循环或重复的节点及越界访问。它不是完整的 glTF 验证器，格式错误可能返回 JSON、数据或参数异常。

不支持 skin、animation、morph target、sparse accessor、非三角形 primitive、额外的顶点语义和其他 required extension，遇到不支持的能力抛出 `NotSupportedException`。空场景不产生空的 `Model3D`。

格式依据：[Khronos glTF 2.0 specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html)。
