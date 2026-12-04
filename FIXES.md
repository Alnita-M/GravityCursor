# 审查报告修复记录

对应文件：`审查报告.md`（2026-11-24）
修复日期：2026-11-24
构建：0 警告 0 错误；自检 9 项全 PASS（退出码 0）

---

## 修复总览

| 编号 | 严重度 | 问题 | 状态 |
|---|---|---|---|
| F-01 | 严重 | 看门狗采样顺序错误，失败分支绕过 | ✅ 已修复并实测 |
| F-02 | 重要 | `SetCursorPos` 失败后仍用目标位置做增量基准 | ✅ 已修复并实测 |
| F-03 | 重要 | 钩子重装状态过早解除 | ✅ 已修复并实测 |
| F-04 | 重要 | 受限通知接线断开 | ✅ 已修复并实测 |
| F-05 | 重要 | 配置无边界校验 | ✅ 已修复并实测 |
| F-06 | 重要 | 坐标对非原子快照 | ✅ 已修复 |
| F-07 | 重要 | 地板偏移符号错误、屏幕缓存不失效 | ✅ 已修复并实测 |
| F-08 | 重要 | 自检测副本、无断言、无退出码 | ✅ 已修复 |
| F-09 | 重要 | .NET 8 已 EOL | ✅ 已迁移到 .NET 10 LTS |
| F-10 | 重要 | 热键注册失败只写日志 | ✅ 已修复 |
| F-11 | 次要 | 托盘与设置状态不同步 | ✅ 已修复 |
| F-12 | 次要 | 启动探测可能留下 1px 偏移 | ✅ 已修复 |
| F-13 | 次要 | 配置非原子写、日志直接删除 | ✅ 已修复 |
| F-14 | 次要 | HICON / Brush 未释放 | ✅ 已修复 |
| F-15 | 次要 | 文档过时 | ✅ 已修复 |

---

## F-01 看门狗（严重）

**问题**：漂移检测发生在 `SetCursorPos` 之后，且 `SetCursorPos` 返回 false 时在检查前就 return，导致外部接管完全漏检。

**修复**（`PhysicsLoop.Tick`）：

1. 在 `SetCursorPos` **之前**，用本拍开头的 `GetCursorPos` 与上一拍已应用位置比较。
2. 双判据：
   - 连续漂移 > 60 拍（250ms）→ 立即暂停
   - 1 秒窗口（240 拍）内漂移 > 30 拍 → 暂停
3. `GetCursorPos` 本身失败也进入暂停分支。

**为什么需要双判据**：外部程序间歇性抢光标时，每个漂移拍都会被下一拍覆盖，连续计数反复归零，只靠"连续 60 拍"永远不触发。窗口计数解决这个问题。

**实测**：外部以 12ms 间隔连续把光标移到 `(2000,200)`：

```text
tick ... drift=0/32
suspend: 光标被外部接管（钩子失权或安全桌面）：连续 0 拍、最近 1 秒内 32 拍位置漂移
notice: 光标被外部接管（钩子失权或安全桌面）：...
```

---

## F-02 增量基准（重要）

**问题**：无论移动是否成功都写 `Last = 目标位置`；失败时目标与真实位置分离，下一条输入会把误差当成手速。

**修复**：

```csharp
Win32.SetCursorPos(targetX, targetY);
Win32.GetCursorPos(out var actual);
bool reached = |actual - target| <= 1;

if (!reached)
{
    _x = actual.X; _y = actual.Y;   // 位置同步，保留速度
    // 增量基准仍然只用 actual
}

_appliedX = actual.X; _appliedY = actual.Y;
State.Last.Set(_appliedX, _appliedY);
```

即：**增量基准永远来自真实位置**，绝不用目标位置。同时新增"持续 2 秒移动不成功 → 暂停"，避免和外部力量长期争夺。

**实测**：外部抢占时日志为 `cursor not moved to 1361,184 (actual 2000,200), retrying`，随后位置与基准保持一致，无跳变。

---

## F-03 钩子重装状态（重要）

**问题**：`RequestReinstall()` 后立即清 `Suspended`，重装失败则永久停用。

**修复**：

- `MouseHook` 增加 `LastInstallUtc`，安装成功才更新。
- `PhysicsLoop` 只有在 `LastInstallUtc > _suspendedAt` 时才清 `Suspended`。
- 失败或未成功时，每 10 秒再次 `RequestReinstall()`，**保持受限状态**。
- 初始安装失败走同一条重试路径（`!_hook.Installed` 分支）。

**实测**：

```text
13:16:14.339 suspend: ...
13:16:24.344 hook reinstall requested
13:16:24.345 hook installed
13:16:24.347 control restored after reinstall
13:16:24.348 engage at ...
```

正好 10 秒，且恢复发生在安装成功之后。

---

## F-04 通知通道（重要）

**问题**：`PhysicsLoop.OnNotice` 从未赋值，`State.Notify` 无调用方，托盘拿不到任何通知。

**修复**：

- `Program`：`physics.OnNotice = State.Notify;`
- `TrayApp`：`State.Notice += OnNotice`，在 UI 线程刷新气泡 + 状态。
- 新增 `RefreshStatus()`：统一刷新托盘 tooltip、菜单状态项、暂停项文字。
- 恢复时也发通知（"控制已恢复"）。

**实测**：日志出现 `notice: ...`，托盘 tooltip 变为"受限"。

---

## F-05 配置校验（重要）

**修复**（`Config`）：

- `Normalize()`：`Gravity 0–8000`、`HandStrength 0–100`、`RestitutionPct 0–100`、`FloorOffset -120–0`。
- 在 `Load()`、`Save()`、`ApplyToState()`、`CaptureFromState()` 中调用。
- 越界时写明确日志。
- `SettingsForm.LoadFromState()` 在钳制显示后**回写 `State`**，保证界面与运行时一致。

**实测**：

```text
ERR config out of range, clamped: gravity -1500->0, hand 999->100, restitution 200->100, floor -9999->-120
```

自检断言：`配置越界被钳制  g=0 hand=100 e=100 floor=-120`。

---

## F-06 坐标原子快照（重要）

**修复**：新增 `CoordPair`（`Coord.cs`），内部一把锁保护 `(X, Y)`：

- `Get()` 返回自洽快照
- `Set(x, y)` / `Add(dx, dy)` 原子提交

`State.Last`、`State.Intent` 都改为 `CoordPair`，钩子与物理线程不再可能读到"新 X + 旧 Y"。

---

## F-07 地板偏移与缓存（重要）

**问题**：`floor = Bottom - 1 - FloorOffset`，负偏移会把目标推到屏幕外，被系统钳制后与目标不一致，触发看门狗；`ScreenBounds.Invalidate()` 从未调用。

**修复**：

- 新签名 `FloorAt(x, y, offset)`：`floor = WorkBottom - offset`，再 `Min(floor, ScreenBottom)`，永不越过显示器物理底边。
- `MsgForm` 处理 `WM_DISPLAYCHANGE` → `ScreenBounds.Invalidate()`。

**实测**（自检）：`地板偏移被钳在屏幕内  floor(-120)=1439 screenBottom=1439`。

---

## F-08 自检门禁（重要）

**问题**：自检复制公式、无断言、写盘失败仍返回 0。

**修复**：

- 新增 `PhysicsCore`（纯函数，无 IO / 无 Win32 / 无全局状态）：`Acceleration()` 与 `Step()`。
- `PhysicsLoop` 与 `SelfTest` **共同调用** `PhysicsCore`，自检测的就是生产公式。
- 9 条断言，任一条失败计数 +1。
- `--selftest` 返回非零退出码；写盘失败也计为失败。
- 自检结果同时写日志。

**实测输出**：

```text
PASS  a ≡ g (手不动)  measured=1500.000 expected=1500 delta=-0.000000
PASS  悬停速度 g/k  a(-375)=0.000
PASS  快速上扫产生负加速度  a(-800)=-1700.0
PASS  下移放大加速度  a(+800)=4700.0
PASS  加速度限幅  a(-1e9)=-25000
PASS  无蓄力（松手后只受 g）  Δvy=450.000 expected=450.000
PASS  落地反弹  bounced=True y=1391.0 vy=-1204
PASS  地板偏移被钳在屏幕内  floor(-120)=1439 screenBottom=1439
PASS  配置越界被钳制  g=0 hand=100 e=100 floor=-120
```

---

## F-09 目标框架（已迁移）

- 目标框架：`net8.0-windows` → **`net10.0-windows`**
- 构建 SDK：10.0.404（装在可写临时目录，因为 `%LOCALAPPDATA%\Microsoft\dotnet` 被拒绝写入）
- 自包含单文件体积：62.9MB → **46.9MB**
- 迁移后回归：构建 0 警告 0 错误；自检 9/9 PASS；实机启动、钩子安装、物理、设置窗全部正常
- 说明：自包含发布不随运行时更新获得安全修补，后续升级需用新 SDK 重新发布

---

## F-10 热键冲突（重要）

**修复**：注册失败时

- 托盘菜单新增只读项「热键：退出热键被占用」/「热键：暂停热键被占用」
- 启动时弹气泡提示"紧急退出请用托盘菜单"
- 日志保留 `hotkeys registered: exit=... pause=...`

---

## F-11 托盘同步（次要）

**修复**：新增 1 秒定时 `RefreshStatus()`：

- tooltip 显示 `g=` 当前值 / 已暂停 / 受限
- 菜单状态项显示「运行中 / 已暂停 / 受限（10 秒后重试）」
- 暂停项文字在「暂停重力 / 恢复重力」之间切换

---

## F-12 启动探测（次要）

**修复**：探测后**无条件** `SetCursorPos(probe.X, probe.Y)`，不再依赖返回值。

---

## F-13 持久化与日志（次要）

- 配置：写 `config.json.tmp` → `File.Replace`（失败回退 Copy+Delete），避免崩溃截断。
- 日志：超 512KB 轮转为 `gravitycursor.log.old`（保留一份历史，不再直接删除）。

---

## F-14 资源释放（次要）

- `MakeIcon` 返回 HICON，退出时 `DestroyIcon`。
- 所有 `SolidBrush` 用 `using` 释放。

---

## F-15 文档（次要）

- `HANDOVER.md` 删除"应用调用了 SHChangeNotify"的错误表述（实际是部署脚本调用）。
- 自检说明改为"会写 `selftest.txt`"，不再声称无副作用。
- `PLAN.md` 顶部标注为历史演进记录。
- 新增本文件 `FIXES.md`。

---

## 死代码清理

| 符号 | 处理 |
|---|---|
| `State.Events` | 删除（钩子不再自增） |
| `Win32.GetForegroundWindow` | 删除（未使用） |
| `TrayApp._hook/_physics/_config` | 删除（构造参数同步精简） |
| `PhysicsLoop.OnNotice` | 已接通到 `State.Notify` |
| `State.Notify` / `State.Notice` | 已形成唯一通知通道 |
| `ScreenBounds.Invalidate` | 已由 `WM_DISPLAYCHANGE` 调用 |

---

## 回归验证

| 项目 | 结果 |
|---|---|
| Release 构建 | 0 警告 0 错误 |
| 自检 | 9/9 PASS，退出码 0 |
| 外部接管检测 | 1 秒窗口 32 拍漂移 → 暂停 ✅ |
| 暂停 → 重装 → 恢复 | 10 秒后重装成功并恢复 ✅ |
| 通知链路 | 日志 `notice:` 出现，托盘状态更新 ✅ |
| 配置越界 | 钳制并记录 ✅ |

**未覆盖**（需真实环境）：多显示器与混合 DPI、管理员窗口/UAC、游戏 Raw Input、1 小时 soak、杀软误报。
