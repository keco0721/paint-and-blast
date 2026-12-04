# 《Paint & Blast》AI 生成 Prompt 库 v1.0

> **文档定位**：美术总监维护的**可直接复制的标准化英文 Prompt 库**。所有 AI 产线（Niji·journey / ComfyUI / 混元3D / Tripo3D）的 Prompt 只能从本文件复制，**不要临场改写关键词**——统一关键词是全项目风格统一的唯一保障。
> **上游口径**：`docs/specs/03_ArtDirection.md`（色板与风格铁律）、`Assets/StreamingAssets/Configs/ArtPalette.json`（色值）。
> **使用方式**：复制 `<PROMPT>` 区块内容 → 替换 `{{}}` 占位符 → 按 `{{参数}}` 表设定参数执行 → 把 seed 记入 `Assets/ArtAI/manifest.json`。

---

## 0. 全局 Prompt 组件（三段拼接法）

所有 Prompt 由三段拼成，**顺序固定**：

```
[主体描述] + [风格锚点 STYLE_ANCHOR] + [负向/参数]
```

### 0.1 STYLE_ANCHOR（风格锚点 · 三产线共用关键词骨架）

```
bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, high-saturation paint splatter accents, clean anime lineart, thick confident linework, no gradients, no photorealism, playful art-classroom mood
```

### 0.2 主体描述常用修饰（按需叠加）
| 需求 | 追加词 |
|:--|:--|
| 角色 | `chibi three-head-tall anime art student, oversized round head, tiny hands, short limbs, large glossy anime eyes, simple white painter apron` |
| 表情 | `face close-up, front-facing, perfectly centered, symmetric, flat frontal view, expression only` |
| 场景 | `anime art classroom, easels and paint buckets, sketch paper walls, bright airy lighting` |
| 贴花 | `single paint splatter, isolated on transparent background, irregular droplet edges, no shadow on ground` |
| 图标 | `game UI icon, flat vector-like cel style, bold black outline, centered, isolated on transparent background` |
| 道具 | `stylized game prop, single object, toon material, flat colors, clean silhouette` |

### 0.3 负向词
| 产线 | Negative |
|:--|:--|
| Niji | `--no text, watermark, signature, photorealistic, 3d render, gradient shading, blurry, extra fingers, cluttered background, dark background, muted desaturated colors` |
| ComfyUI | `text, watermark, signature, photorealistic, 3d render, gradient, soft airbrush shading, blurry, lowres, jpeg artifacts, extra fingers, cluttered background, muted desaturated colors, dark background` |
| 混元3D / Tripo3D | `character, person, human, human body, face, head, hands, fingers, rig, armature, skeleton, bone, skin, weapon, gun, vehicle, animal, creature, text, logo, watermark, photorealistic texture, grunge, dark background` |

---

## 1. Niji·journey（概念 / UI / 2D 颜艺表情）

### 1.1 全局参数
```
--niji 6 --ar 16:9 --style expressive --stylize 250 --no text, watermark, photorealistic, 3d render, gradient shading, blurry
```
> 角色一致性用 `--cref <角色参考图URL> --cw 100`；风格一致性用 `--sref <风格参考图URL> --sw 80`。

### N-01 主角概念三视图（角色造型定稿）
```
chibi three-head-tall anime art student, oversized round head, tiny hands, short limbs, large glossy anime eyes, simple white painter apron, oversized hoodie, big round paintbrush in hand, front view, side view, back view, character turnaround sheet, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, high-saturation paint splatter accents, clean anime lineart, thick confident linework, no gradients, playful art-classroom mood --ar 3:2 --style expressive --stylize 200 --no text, watermark, photorealistic, 3d render, blurry, extra fingers, cluttered background
```

### N-02 颜艺表情原型 · 正常（normal）
```
face close-up of a chibi three-head-tall anime art student, front-facing, perfectly centered, symmetric, flat frontal view, expression only, calm confident smile, relaxed eyebrows, large glossy anime eyes, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients --ar 1:1 --style expressive --stylize 150 --cref {{CHAR_REF_URL}} --cw 100 --no text, watermark, photorealistic, 3d render, extra fingers, background elements
```

### N-03 颜艺表情原型 · 咬牙开火（firing）
```
face close-up of a chibi three-head-tall anime art student, front-facing, perfectly centered, symmetric, flat frontal view, expression only, bared teeth grit determination, narrowed eyes, clenched jaw, dynamic forward lean, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients --ar 1:1 --style expressive --stylize 150 --cref {{CHAR_REF_URL}} --cw 100 --no text, watermark, photorealistic, 3d render, extra fingers, background elements
```

### N-04 颜艺表情原型 · 惊恐受击（hurt）
```
face close-up of a chibi three-head-tall anime art student, front-facing, perfectly centered, symmetric, flat frontal view, expression only, panicked shock, wide open eyes, open mouth, sweat drop, small shock lines, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients --ar 1:1 --style expressive --stylize 150 --cref {{CHAR_REF_URL}} --cw 100 --no text, watermark, photorealistic, 3d render, extra fingers, background elements
```

### N-05 颜艺表情原型 · 蚊香眼淘汰（eliminated）
```
face close-up of a chibi three-head-tall anime art student, front-facing, perfectly centered, symmetric, flat frontal view, expression only, spiral swirl dizzy eyes, blank flat mouth, knocked out silly expression, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients --ar 1:1 --style expressive --stylize 150 --cref {{CHAR_REF_URL}} --cw 100 --no text, watermark, photorealistic, 3d render, extra fingers, background elements
```

### N-06 场景概念 · 美术教室（关卡氛围参考）
```
anime art classroom interior, wooden easels, stacked paint buckets, sketch paper walls, scattered brushes and palettes, bright airy daylight, minimal cel shading, bold black ink outlines, flat two-tone shading, high-saturation paint splatters on the floor, clean anime lineart, mostly white and cream background, no gradients, playful cheerful mood --ar 16:9 --style expressive --stylize 250 --no text, watermark, photorealistic, 3d render, gradient shading, blurry, dark atmosphere, cluttered messy composition
```

### N-07 场景概念 · 结算画廊（颁奖展台）
```
anime art gallery exhibition room, white walls, blank canvases on wooden easels, spotlight beams, wooden pedestal display stand, confetti of paint splatters in the air, bright sketch-paper white background, bold black ink outline, flat cel shading with two-tone steps, high-saturation accent colors, clean anime lineart, no gradients --ar 16:9 --style expressive --stylize 250 --no text, watermark, photorealistic, 3d render, gradient shading, blurry, dark atmosphere
```

### N-08 UI 视觉稿 · 画板面板（Drawing 阶段 HUD）
```
game UI concept sheet for a paint drawing panel, large square white sketch canvas with faint grid, six round paint swatch buttons in vermilion crimson red, cobalt electric blue, lemon yellow, acid lime green, charcoal black, pure white, chunky bold black outline UI, rounded rectangle card, flat cel shading, clean vector-like anime UI style, bright white background, no gradients --ar 16:9 --style expressive --stylize 150 --no text, letters, watermark, photorealistic, 3d render, gradient, blurry
```

### N-09 UI 视觉稿 · 回合结算卡（搞笑颁奖）
```
game UI concept sheet for a funny award results card, white paper card with torn sketch paper edges, big bold black outline frame, three podium slots, paint splatter confetti, flat cel shading, chunky rounded comic UI, bright white background, vermilion crimson red and lemon yellow accents, no gradients --ar 16:9 --style expressive --stylize 150 --no text, letters, watermark, photorealistic, 3d render, gradient, blurry
```

### N-10 标题 Logo（主视觉草案）
```
hand-drawn game logo, thick black ink brush lettering shape, paint splatter accent around the letters, vermilion crimson red and cobalt electric blue and lemon yellow drips, bold cel shaded style, bright sketch-paper white background, clean anime lineart, no gradients --ar 1:1 --style expressive --stylize 300 --no text, letters, words, watermark, photorealistic, 3d render, gradient, blurry
```
> 实际出图时用 `--no text` 反向控制：Logo 走**矢量绘制或手绘**路线，AI 只出"字体风格参考"与"飞溅装饰层"，字形由美术总监手工排版（避免 AI 乱字）。

### N-11 道具概念 · 木质画架（供 3D 产线参考）
```
stylized game prop concept, wooden tripod easel, blank white canvas, paint bucket beside it, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients, single object centered --ar 1:1 --style expressive --stylize 150 --no text, watermark, photorealistic, 3d render, gradient, blurry, person, human, character
```

---

## 2. ComfyUI（贴花 / 图标 / 特效）

### 2.1 推荐工作流与参数
| 项 | 设置 |
|:--|:--|
| 基础模型 | 动漫向 SDXL checkpoint（如 `Animagine XL 4.0` / `AnyLoRA` 系） |
| 采样器 | DPM++ 2M Karras，`steps 28~36`，`CFG 5~7` |
| 尺寸 | 贴花/图标 `1024×1024`（先高分辨率生成再缩到 512/256），贴图 `1024×1024` |
| 抠图 | `RemBg` / `isnet-anime` 抠图节点，输出 RGBA |
| 对齐 | 脸表情需 `FaceDetailer` 关闭 + 手动居中裁切 |
| 风格一致 | LoRA：`Anime Cel Shade / Ink Outline`（权重 0.6~0.8）；或 `IPAdapter` 引用 Niji 出的风格参考图（权重 0.5） |
| 贴花平铺 | 冰面等需 seamless → ComfyUI `Tile`/offset 采样或生成后 `offset` + 蒙版拼接 |

### 2.2 统一正向模板
```
{{SUBJECT}}, {{STYLE_ANCHOR}}
```
> `STYLE_ANCHOR` 直接取 §0.1 字符串。

### C-01 颜料飞溅贴花 · 朱红（爆炸残留）
```
single vermilion crimson red paint splatter, isolated on transparent background, irregular droplet edges, starburst impact center, scattered small droplets, bright sketch-paper white background, bold uniform black ink outline, flat cel shading with two-tone steps, clean anime lineart, no gradients, no photorealism <lora:cel_shade:0.7>
```
> 其余 5 色只替换主色 token：`cobalt electric blue` / `lemon yellow` / `acid lime green` / `charcoal black` / `pure white eraser`。
> **炭黑与纯白注意**：这两色需加 `dark ink outline only, white background clearly visible` 以免丢失轮廓。

### C-02 地面效果贴花 · 冰面（无缝平铺）
```
seamless tileable icy blue paint floor coating, pale cobalt electric blue translucent glaze over white sketch paper, subtle crackle lines, flat cel shading with two-tone steps, bold uniform black ink outline accents, clean anime lineart, top-down flat view, even lighting, no gradients --tile
```

### C-03 地面效果贴花 · 蹦床
```
top-down flat view of a lemon yellow coil spring trampoline painted on white sketch paper, concentric yellow rings, bold black ink outline, flat cel shading, high saturation, clean anime lineart, no gradients
```

### C-04 地面效果贴花 · 腐蚀
```
top-down flat view of an acid lime green corrosive slime puddle, bubbling blobs, irregular organic edges, bold black ink outline, flat cel shading with two-tone steps, high saturation, clean anime lineart, no gradients
```

### C-05 地面效果贴花 · 炭黑掩体（2D 预览/贴纸）
```
charcoal black solid block sticker, hand-drawn chunky marker strokes, slight edge roughness, bold black ink outline, flat cel shading, isolated on transparent background, no gradients
```

### C-06 地面效果贴花 · 擦除缺口
```
torn white sketch paper hole, ripped jagged edges showing the background, pencil scribble marks around the rim, bold black ink outline, flat cel shading, isolated on transparent background, no gradients
```

### C-07 UI 图标 · 颜料罐 ×6
```
game UI icon of a paint can, chunky rounded comic shape, bold black ink outline, flat cel shading, {{COLOR_TOKEN}}, clean vector-like anime UI, centered, isolated on transparent background, no gradients, no text --ar 1:1
```
> `{{COLOR_TOKEN}}` 取 §0.2 六色英文 token；统一 `--ar 1:1`。

### C-08 UI 图标 · 刷子 / 橡皮 / 枪 / 骷髅 / 奖杯 / 计时器
```
game UI icon of a {{OBJECT}}, chunky rounded comic shape, bold black ink outline, flat cel shading, clean vector-like anime UI, centered, isolated on transparent background, no gradients, no text --ar 1:1
```
| `{{OBJECT}}` 取值 |
|:--|
| 刷子 | `wide flat paintbrush with thick bristles` |
| 橡皮 | `chunky white rectangular eraser with worn corners` |
| 枪 | `simple cartoon water gun silhouette` |
| 骷髅 | `simple cartoon skull with X eyes` |
| 奖杯 | `small trophy cup with paint drips` |
| 计时器 | `round stopwatch with a swinging hand` |

### C-09 特效贴花 · 爆点星芒（8 帧序列，逐帧同 seed）
```
anime impact star burst flash, sharp radiating spikes, vermilion crimson red and lemon yellow, bold black ink outline, flat cel shading, centered on transparent background, no gradients
```
> 序列做法：固定 `seed`，只改 `frame` 关键词（`frame 1` ~ `frame 8`），或用 `AnimateDiff` + 同 seed。

### C-10 特效贴花 · 冲击环
```
anime shockwave impact ring, thin rough hand-drawn ring, vermilion crimson red, bold black ink outline, flat cel shading, centered on transparent background, no gradients
```

### C-11 可平铺贴图 · 素描纸
```
seamless tileable white sketchbook paper texture, very subtle fibers, faint pencil grid lines, extremely low contrast, flat, no shading, no vignette --tile
```

### C-12 可平铺贴图 · 木纹（画架/桌面）
```
seamless tileable light wood grain, honey beige, hand-drawn anime prop texture, simple clean strokes, low contrast, flat cel style, no gradients --tile
```

### C-13 道具贴纸（美术室小物件，用于墙面装饰）
```
sticker sheet of art class items, white eraser, pencil sharpener, ruler, small paint palette, chunky black ink outline, flat cel shading, clean anime lineart, isolated on transparent background, bright white background, no gradients, no text --ar 16:9
```

---

## 3. 混元3D / Tripo3D（静态美术室道具）

### 3.1 硬性前置（不可绕过）
- ✅ 本产线**只产静态网格**：无骨骼、无蒙皮、无动画、无人形。
- ❌ **严禁产出主角角色模型/骨骼/绑定**（见 `03_ArtDirection.md` §0 A3、§6 F1~F3）。
- 生成后**必须人工检视**：若出现人手、人脸、人形轮廓，**直接丢弃重生成**，不得"改造使用"。

### 3.2 通用模板
```
{{PROP_DESCRIPTION}}, single object, centered, clean white background, stylized game prop, toon material, flat colors, bold high-contrast black outline, simple readable silhouette, soft even studio lighting, game asset, 4k
```
负向：`character, person, human, human body, face, head, hands, fingers, rig, armature, skeleton, bone, skin, weapon, gun, vehicle, animal, creature, text, logo, watermark, photorealistic texture, grunge, dark background`

### 3.3 道具 Prompt 清单

| ID | 道具 | Prompt（主体段，接通用模板与负向词） |
|:--|:--|:--|
| P-01 | 木质画架（高） | `a tall wooden tripod A-frame easel holding a blank white canvas, honey beige wood, visible brush strokes texture` |
| P-02 | 木质画架（矮桌架） | `a small wooden tabletop easel with a tiny blank white canvas` |
| P-03 | 颜料桶（开口） | `an open cylindrical metal paint bucket with white paint inside and drips on the rim, light grey metal` |
| P-04 | 颜料桶（倒扣洒出） | `an upside-down paint bucket with a spilled puddle of vermilion crimson red paint beside it` |
| P-05 | 颜料桶（带盖堆叠） | `three stacked paint buckets with closed lids, different sizes, light grey metal, clean simple shapes` |
| P-06 | 调色盘 | `a wooden artist palette with blobs of colorful paint, thumb hole, smeared paint texture` |
| P-07 | 白色橡皮 | `a chunky white rectangular eraser with worn rounded corners` |
| P-08 | 削笔器 | `a small metal pencil sharpener with a round dial and a hole` |
| P-09 | 卷起画纸 | `a rolled up white sketch paper tube standing upright, slightly unrolled at the top` |
| P-10 | 铅笔盒 | `an open rectangular pencil case with a few colored pencils inside` |
| P-11 | 圆凳 | `a round wooden stool with three legs, honey beige wood` |
| P-12 | 美术工作台 | `a sturdy wooden work table with paint stains on the surface, thick square legs` |
| P-13 | 水洗桶 | `a wide metal water bucket with a round brush soaking inside, light grey metal` |
| P-14 | 洗笔筒 | `a cylindrical ceramic cup holding paintbrushes with bristles up` |
| P-15 | 废纸篓 | `a wire mesh waste basket filled with crumpled sketch papers` |
| P-16 | 落地画框 | `an empty wooden picture frame leaning against a wall, clean rectangular hollow frame` |
| P-17 | 展台 | `a small square wooden display pedestal for an exhibition, clean flat top` |
| P-18 | 画室吊灯 | `a simple conical metal pendant lamp shade hanging from a cord` |
| P-19 | 射灯 | `a small cylindrical studio spotlight on a tripod base` |
| P-20 | 画板夹 | `a wooden clipboard with a blank white sheet and a metal clip on top` |

### 3.4 后期处理（3D 产线产出后必做）
1. **去背/清背景**：导出时保证纯白或透明背景。
2. **减面**：单道具 ≤ 20k tris，超出则用 Tripo 的减面预设或 Blender `Decimate`（比例 ≤ 40%）。
3. **法线**：重算 + 平滑（`Shade Smooth` + `Auto Smooth 30°`），保留硬边转折。
4. **材质**：统一换成项目赛璐璐材质（顶点色或单色 + `skill_04` 描边），**不使用写实 PBR 贴图**；颜色一律取 `ArtPalette.json`。
5. **描边**：背面外扩法（inverted hull），线宽对齐 §1.2（道具 5px 等效）。
6. **命名落盘**：`Assets/ArtAI/Models3D/PB_P_<道具>_tripo_<seed>.fbx`，并登记 manifest。

---

## 4. Prompt 快速索引

| 需求 | 用哪条 |
|:--|:--|
| 角色造型定稿 | N-01 |
| 4 个颜艺表情原型 | N-02 ~ N-05 |
| 场景氛围参考 | N-06 / N-07 |
| UI 视觉稿 | N-08 / N-09 / N-10 |
| 3D 道具的造型参考 | N-11 |
| 颜料飞溅贴花 | C-01（换 6 色） |
| 地面效果贴花 | C-02 ~ C-06 |
| UI 图标 | C-07 / C-08 |
| 特效序列 | C-09 / C-10 |
| 可平铺贴图 | C-11 / C-12 |
| 静态美术室道具 | P-01 ~ P-20 |

---

## 5. 禁止事项（Prompt 层）

- ❌ 任何 Prompt 中出现 `realistic / photorealistic / octane / unreal engine render / PBR` 等写实权重。
- ❌ 任何 3D 产线 Prompt 出现 `character / person / human / anime girl / chibi character / figurine / statue of a person / mascot`（含"手办"字样）。
- ❌ 任何 Prompt 出现 `dark background / night / neon glow / gradient sky`。
- ❌ 禁止在 Prompt 中硬编码表外色值——颜色一律用 §0.2 / §2.2 的英文 token，落地后再用 `ArtPalette.json` 校正。
- ❌ 禁止同一批资产跨产线换风格锚点（Niji 的锚点与 ComfyUI 的锚点必须完全一致）。

---

## 6. 变更记录
| 版本 | 日期 | 变更 |
|:--|:--|:--|
| v1.0 | 2026-12-01 | 首版：Niji 11 条 / ComfyUI 13 条 / 3D 道具 20 条；统一 STYLE_ANCHOR 与负向词；落实"3D 禁产角色"红线 |
