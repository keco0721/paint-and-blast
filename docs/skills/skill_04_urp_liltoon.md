# Skill-04: URP-LilToon-Visuals（二次元渲染与表现护栏）

实现体素武器、角色颜料溅身与 2D 颜艺表情时遵守以下极简方案：
1. **体素武器 Shader（1 DrawCall）**：
   - 编写兼容 Unity 2022.3 URP 的 HLSL Shader（`Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }`）。
   - 使用 `Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl` 与 `Lighting.hlsl`。
   - 顶点着色器读取 `float4 color : COLOR`，片元着色器结合 `GetMainLight()` 的 `dot(normalWS, light.direction)` 做二阶赛璐璐明暗（`step(0.25, ndotl)` 混合暗部系数 `0.72` 与亮部 `1.0`）。
2. **2D 颜艺表情切换（零 GC）**：
   - 使用一张 `2×2` 表情图集（左下/右下/左上/右上分别对应：正常、咬牙开火、惊恐受击、蚊香眼淘汰）。
   - 脚本禁止直接访问 `renderer.material`（会实例化新材质导致内存泄露），必须使用缓存的 `MaterialPropertyBlock` 修改 `_BaseMap_ST`（URP）或 `_MainTex_ST`（LilToon）的偏移量。
3. **角色颜料溅身**：
   - 不做复杂的运行时 RenderTexture 贴花烘培。
   - 在角色材质（LilToon 第 2 层贴图或 URP 自定义 Shader）上暴露 `_SplatterColor` 与 `_SplatterAmount`（0~1），受击时通过 `MaterialPropertyBlock` 叠加强度并更新颜色，回合重置归零。
