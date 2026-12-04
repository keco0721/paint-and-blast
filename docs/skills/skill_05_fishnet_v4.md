# Skill-05: FishNet-V4-SteamP2P（联机同步护栏）

编写联机代码时严格锁定 **Fish-Networking v4** 与 **Host 权威** 架构，禁止混用 v3 旧语法：
1. **FishNet v4 必用语法**：
   - 命名空间：`using FishNet;`、`using FishNet.Object;`、`using FishNet.Object.Synchronizing;`、`using FishNet.Connection;`。
   - 同步变量必须使用 v4 泛型类写法：`public readonly SyncVar<int> Health = new SyncVar<int>();`（**严禁写 v3 的 `[SyncVar] public int Health;` 特性写法！**）。
   - 监听变化使用 `Health.OnChange += OnHealthChanged;`。
   - RPC 特性使用 `[ServerRpc]` 与 `[ObserversRpc]`，服务器状态判断用 `IsServerInitialized`，本地权限判断用 `IsOwner`。
2. **画枪与破坏同步铁律**：
   - 画作只允许同步 `byte[1024]`，**严禁**同步 `Mesh`、`Vector3[]` 或 `Texture2D`。
   - 客户端上传 `byte[1024]` 后，服务端必须校验 `pixels != null && pixels.Length == 1024`，再广播给所有客户端本地确定性重建。
   - 橡皮擦破坏地板仅通过 `[ObserversRpc]` 同步 `ushort tileId`（2 字节）。
3. **主播保护模式（纯本地零流量）**：
   - 维护本地静态开关 `StreamerMode.Enabled`。开启时，所有非本机玩家（`!IsOwner`）的武器渲染自动替换为纯色默认方块，不发任何网络包。
4. **不确定 API 时**：优先调用 Context7 MCP 查询 `Fish-Networking` 最新文档，切勿猜测。
