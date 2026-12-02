# 长牌微信小游戏（团结引擎工程）

竖屏长牌（跑胡子 / 十三张）微信小游戏框架：纯 C#，包含登录、大厅、牌桌三大场景，protobuf 网络层（含心跳、断线重连），UI 管理器与可扩展的面板体系。

## 1. 环境要求

| 项目 | 要求 |
| --- | --- |
| 编辑器 | **团结引擎 1.8.5**（内核 Unity 2022.3.62t7），需通过团结 Hub 安装 |
| 平台模块 | 构建微信小游戏需安装 **WeixinMiniGameSupport** |
| 文本组件 | 使用 TextMeshPro（工程自带 TMP 资源） |
| 系统 | Windows（路径含中文也可以） |

> 本目录是纯净工程，**不包含** `Library / Temp / Logs / obj / UserSettings / .vs / *.csproj / *.sln`，首次打开会自动重建。

## 2. 首次打开

1. 团结 Hub → 「添加」→ 选择本目录。
2. 用团结引擎 1.8.5 打开，等待首次导入（约 1~3 分钟，含 131 MB 微信小游戏 SDK）。
3. 打开 `Assets/Scenes/Login.unity`，点击 Play。
4. 若 Console 提示缺少 `WeixinMiniGameSupport`，到 Hub 的对应编辑器版本里安装该模块后重启。

## 3. 目录结构

```
Assets/
  Scenes/                 Login.unity / Lobby.unity / GameWindows.unity
  Resources/UI/           运行时加载的 UI 预制件（Panel_Login/Lobby/Table）
  Prefabs/UI/             弹窗预制件（商城、背包、排行、邮件、设置、公告、场次、退出房间、购买确认）
  Prefabs/Table/          Card / Seat 预制件
  Protos/changpai.proto   协议定义
  Protos 生成代码          Assets/Scripts/Net/Protocol/Changpai.cs
  Scripts/Net/            帧编解码、protobuf 编解码、网络管理、GameNet、Mock 联调
  Scripts/Core/           启动引导、场景跳转
  Scripts/UI/             UIManager、UIPanel、控件查找、加载器
  Scripts/Game/           登录 / 大厅 / 牌桌控制器与各面板脚本
  Editor/                 场景与预制件生成器、面板脚本生成器
  Plugins/                Google.Protobuf 等运行库
Packages/
  com.qq.weixin.minigame/ 微信小游戏官方转换 SDK（内嵌包）
ProjectSettings/          场景列表、Player 设置等
```

## 4. 场景说明

| 场景 | 说明 |
| --- | --- |
| `Login` | 登录 UI 由 `LoginSceneBootstrap` 从 `Resources/UI/Panel_Login` 加载 |
| `Lobby` | `UIRoot` 上的 `UISceneBootstrap` 加载 `UI/Panel_Lobby`（带进度条） |
| `GameWindows` | 牌桌场景（原 Table 更名），加载 `UI/Panel_Table`；服务器场景键仍兼容 `"table"` |

场景里只有 `Main Camera`、`EventSystem`、`UICanvas/UIRoot`、`GameRoot`，所有界面都在独立预制件中，运行时加载。

## 5. 运行与联调

`GameRoot` 上的 `NetworkManager` 默认：

- `Use Mock Server = true`：使用内置 `MockServer` 模拟协议，可离线跑通登录、大厅、进桌、出牌、断线重连。
- `Server Url = ws://127.0.0.1:9000/ws`：关闭 Mock 后连接真实服务器。

真实服务器地址规则：

| 平台 | 地址写法 |
| --- | --- |
| 编辑器 / PC | `ws://host:port/path` |
| 微信小游戏 | `tcp://host:port`（`ws://` 也会按同端口 TCP 直连） |

## 6. 网络协议

帧格式：`[4 字节大端长度][Envelope]`

`Envelope { uint cmd; uint seq; int32 code; string msg; bytes body; }`，`body` 为 protobuf 消息。

`GameNet` 接口（发送 `Req`，接收 `Resp`）：

```csharp
// 单向发送
GameNet.Req(MessageIds.ReadyReq, new ReadyReq { Ready = true });

// 请求并等待同 seq 回包（code != 0 / 超时 / 解析失败走 onError）
GameNet.Req<LobbyInfoResp>(MessageIds.LobbyInfoReq, new LobbyInfoReq(),
    resp => { /* 成功 */ },
    err  => { /* 失败 */ });

// 注册接收（推送或回包），相同命令号会覆盖
GameNet.Resp<RoomStatePush>(MessageIds.RoomStatePush, OnRoomStatePush);

// 注销
GameNet.Unregister(MessageIds.RoomStatePush);
```

- 心跳：5 秒一次，12 秒无响应判定超时。
- 断线重连：指数退避 1s → 10s，成功后发送 `ReconnectReq` 恢复会话。
- 所有回调都在主线程执行，可直接操作 UI。

### 新增一条协议

1. `Assets/Protos/changpai.proto` 增加 `XxxReq` / `XxxResp`。
2. 重新生成 C#：

```bash
protoc --proto_path=Assets/Protos --csharp_out=Assets/Scripts/Net/Protocol Assets/Protos/changpai.proto
```

3. `Scripts/Net/MessageIds.cs` 增加命令号。
4. `Scripts/Net/MessageRegistry.cs` 注册回包解析器：`{ MessageIds.XxxResp, XxxResp.Parser }`（**必做**，否则解析会报“未注册的消息命令号”）。
5. 用 `GameNet.Req / Req<T> / Resp<T>` 编写业务。

## 7. UI 框架

- `UIManager`：同一时间最多显示 **5 个**面板，超出时销毁最底层；面板关闭后立即销毁，不保留隐藏实例。
- 支持任意层级：大厅 → 商城（一级）→ 购买确认（二级）→ 关闭返回商城 → 关闭返回大厅。
- `UIPanel` 暴露完整生命周期，新面板按需重写：
  `Awake / OnEnable / Start / Update / LateUpdate / FixedUpdate / OnDisable / OnDestroy / OnPreOpen / OnOpen / OnOpened / OnPreClose / OnClose / OnClosed`，以及 `Closed` 事件。
- 控件获取统一使用 `this.FindComponent<T>("路径")`（扩展方法，带缓存与过期清理），不要再用 `[SerializeField]` 拖引用。

### 编辑器工具

| 菜单 / 按钮 | 作用 |
| --- | --- |
| `长牌/生成全部场景与预制件` | 重新生成全部 UI 预制件、场景与 Build Settings |
| `长牌/面板脚本生成器` | 按预制件层级生成面板脚本（只生成 `Awake / OnOpen / OnClose`） |
| 面板脚本 Inspector 的「刷新组件获取」 | 预制件改完层级后，刷新脚本里的控件字段与 Awake 获取代码 |

控件节点命名前缀（生成器按此识别）：

| 前缀 | 组件 |
| --- | --- |
| `_btn` | Button |
| `_txt` | TMP_Text（无则 Text） |
| `_img` | Image |
| `_tog` | Toggle |
| `_sil` | Slider |
| `_scr` | ScrollRect |
| `_tr` | Transform |
| `_input` | TMP_InputField（无则 InputField） |

## 8. 微信小游戏构建

1. 微信小游戏 SDK 已内嵌：`Packages/com.qq.weixin.minigame`（`com.qq.weixin.minigame` 0.1.1），无需再导入 `.unitypackage`。
2. 在团结 Hub 安装 `WeixinMiniGameSupport` 模块。
3. `File → Build Settings` 切换到 **Weixin MiniGame** 平台，填写 AppID 后 Build。
4. 网络层在微信构建下自动使用 `WxSocketTransport`（`WX.InitSDK` + `WXTCPSocket`），编辑器下自动使用 `WebSocketTransport`，业务代码无需区分。
5. 上线前需在微信公众平台后台把 socket 域名加入**合法域名**；`WXTCPSocket` 是明文 TCP，服务端需开放裸 TCP 端口（不支持 wss/TLS）。

## 9. 常见问题

| 现象 | 处理 |
| --- | --- |
| 编译报 `CS2001`（找不到刚删除的脚本） | 旧缓存，重新触发一次编译即可 |
| 提示缺少 `WeixinMiniGameSupport` | 团结 Hub → 该编辑器版本 → 添加模块 |
| 报“未注册的消息命令号” | 在 `MessageRegistry` 注册对应 `XxxResp.Parser` |
| 微信小游戏连不上 | 检查后台 socket 合法域名、是否用 `tcp://host:port`、Mock 是否已关闭 |
| 界面控件为空 | 检查节点是否按前缀命名，或点「刷新组件获取」 |
| 首帧看不到 UI | `UISceneBootstrap` 异步加载，属正常现象 |

## 10. 已知限制

- 微信小游戏的连接仅在编辑器与代码层验证过，未做真机 / 微信开发者工具联调。
- `LobbyController` / `TableController` 及 `CardView` / `SeatView` 仍使用 Inspector 序列化引用。
- 所有界面为「组件 + 文字」占位样式，替换美术资源后即可使用。

---
工程版本：2026-11-30
