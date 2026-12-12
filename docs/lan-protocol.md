# DroidLink 局域网直连协议 v1

手机端 App 只需实现本文档描述的三个部分：**UDP 发现**、**配对换令牌**、**文件收发**，
即可与电脑端互通，全程不依赖 ADB。

电脑端实现位于 `DroidLink.Infrastructure/Lan/LanChannel.cs`，
协议常量与路径校验位于 `DroidLink.Core/Lan/`。

---

## 1. 端口

| 用途 | 协议 | 端口 |
| --- | --- | --- |
| HTTP API | TCP | 47800（被占用时自动顺延到 47805） |
| 自动发现 | UDP | 47801 |

实际 HTTP 端口以发现应答里的 `port` 字段为准，**不要写死 47800**。

---

## 2. 自动发现（UDP）

手机向广播地址 `255.255.255.255:47801` 发送：

```json
{ "type": "droidlink.discover", "version": 1 }
```

电脑在同一端口应答（单播回给报文来源地址）：

```json
{
  "type": "droidlink.announce",
  "version": 1,
  "name": "EXAMPLE-PC",
  "port": 47800,
  "id": "EXAMPLE-PC",
  "paired": true
}
```

- 用**应答报文的来源 IP** 作为电脑地址，无需用户输入。
- `paired` 表示这台电脑上是否已存在有效令牌；不代表当前手机配对过，不能直接据此发送令牌。
- 建议 2 秒超时、最多重发 3 次；部分路由器会拦截广播，失败时退回手动输入地址。

---

## 3. 配对

电脑端「无线连接 → 局域网直连通道」卡片上显示 6 位配对码，同时展示二维码。

### 3.1 二维码 / 深链（推荐）

二维码内容就是一个链接：

```
droidlink://pair?v=1&h=192.168.1.2&p=47800&c=405699&n=EXAMPLE-PC
```

| 参数 | 含义 |
| --- | --- |
| `v` | 协议版本，当前为 1 |
| `h` | 电脑的局域网地址 |
| `p` | HTTP 端口 |
| `c` | 6 位配对码 |
| `n` | 电脑名称（可选，用于展示） |

使用手机 DroidLink 内的「扫码配对」，确认目标后调用配对接口。新版二维码省略 n，配对成功后读取服务器返回的 name。

### 3.2 接口配对

```
POST /api/pair
Content-Type: application/json

{ "code": "405699", "device": "Pixel 9" }
```

成功 `200`：

```json
{ "token": "<example-token>", "name": "EXAMPLE-PC" }
```

失败 `401`：

```json
{ "error": "配对码不正确或已过期" }
```

规则：

- 配对码 **10 分钟有效、一次性使用**，成功后电脑端立即轮换出新码。
- 连续输错 5 次，电脑端自动作废旧码并换新，旧的尝试全部失效。
- Windows 1.1.0 将最近 12 条令牌的 SHA-256 摘要存入配置目录 lan-trust.txt，可撤销全部。安卓 0.2.0 在应用私有 SharedPreferences 保存最后一台电脑和令牌，禁用自动备份。
- 自动重连先尝试保存地址，失败后通过 UDP 重新发现。向 /api/ping?nonce=... 发送 32 个十六进制字符的随机串。服务器返回 proofs 数组，每个元素为 HMAC-SHA256(SHA256(UTF8(token)), ASCII(nonce)) 的十六进制值。手机验证通过后才向候选地址发送 Bearer 令牌。旧版电脑缺少此功能。
- 该校验用于减少连错电脑的风险。HTTP 流量未加密，仅在可信局域网中使用。

---

## 4. 鉴权

除 `/api/ping` 与 `/api/pair` 外，所有请求必须带：

```
Authorization: Bearer <token>
```

缺失或失效返回 `401`。

---

## 5. 接口

所有路径参数 `path` 都是**相对电脑端根目录**的路径（默认 `%UserProfile%\Downloads\DroidLink`），
使用 `/` 分隔；空字符串表示根目录。

### GET /api/ping（无需鉴权）

```json
{ "service": "DroidLink", "version": 1, "name": "EXAMPLE-PC", "app": "1.0.0" }
```

### GET /api/info

```json
{ "name": "EXAMPLE-PC", "version": "1.0.0", "pairedDevices": 1 }
```

### GET /api/files?path=inbox

```json
[
  { "name": "照片", "isDirectory": true, "size": 0, "modifiedAt": "2026-11-05T21:39:05+08:00" },
  { "name": "hello.txt", "isDirectory": false, "size": 34, "modifiedAt": "2026-11-05T21:39:05+08:00" }
]
```

目录在前、文件在后，均按名称排序；隐藏项会被过滤。

### GET /api/files/content?path=inbox/hello.txt

返回文件字节流，支持 `Range`（可断点续传）：

```
GET /api/files/content?path=video.mp4
Range: bytes=10485760-

HTTP/1.1 206 Partial Content
Content-Range: bytes 10485760-104857599/104857600
```

客户端把已下载的字节数作为 Range 起点，服务端返回剩余部分，直接追加写入即可。
若服务端忽略 Range 返回 `200`，客户端必须**从头覆盖写**，避免拼出损坏文件。
响应头带 `Content-Disposition: attachment; filename=...`。

### POST /api/files?path=inbox&name=hello.txt

请求体**直接是文件内容**（`application/octet-stream`），不是 multipart。
适合小文件一次传完。

成功：

```json
{ "success": true, "path": "inbox/hello.txt", "bytes": 34, "error": null }
```

服务端先写 `*.droidlink-<guid>.part`，完成后原子替换，失败自动清理，不会留下半个文件。

### 可续传上传（大文件推荐）

分三步：查偏移 → 按片追加 → 收尾。

**1）查询已收到的字节数**

```
GET /api/files/upload/offset?path=movies&name=video.mp4

{ "received": 10485760 }
```

**2）从该位置追加一段（建议 1 MB / 片）**

```
POST /api/files/upload/chunk?path=movies&name=video.mp4&offset=10485760
Content-Type: application/octet-stream

<二进制分片>

{ "received": 11534336 }
```

`offset` 必须等于服务器当前长度，否则返回：

```
HTTP 409
{ "error": "偏移量不匹配…", "received": 11534336 }
```

客户端按 `received` 重新对齐后继续，不要清空重传。

**3）收尾**

```
POST /api/files/upload/complete?path=movies&name=video.mp4

{ "success": true, "path": "movies/video.mp4", "bytes": 104857600, "error": null }
```

临时文件为 `<目标文件>.droidlink-part`，**不会出现在目录列表里**，
中断后已传部分会保留，重试即可续传。

---

## 6. 错误

| 状态码 | 含义 |
| --- | --- |
| 400 | 路径非法（越界 / 含盘符 / 保留名）或缺少文件名 |
| 401 | 令牌无效，或配对码错误、过期 |
| 403 | 目标目录无权限 |
| 404 | 目录或文件不存在 |
| 500 | 磁盘读写失败 |

错误响应体统一为 `{ "error": "中文说明" }`。

---

## 7. 手机端实现状态

参考实现位于 android/。LanClient 负责发现、重连验证与分片传输，ScanActivity 使用 CameraX 和 ZXing Core 扫码，Prefs 记录上次配对。

> Windows 首次监听时可能弹出防火墙提示，需要允许「专用网络」入站，
> 否则手机连不上（表现为 UDP 能收到应答但 TCP 连接超时）。
