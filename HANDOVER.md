# GravityCursor 交接说明

> 让 **Windows 的真实鼠标光标**受重力：手是**力源**，不是位置约束。

---

## 1. 一句话说清设计

```
a = g + k · v手
```

- 手不动（`v手 = 0`）→ `a ≡ g`，纯自由落体
- 手向上移 → `a` 实时减小，快到 `g/k` 时悬停，更快则上升
- 手向下移 → `a` 增大，加速坠落
- 水平方向直接跟手，无滞后
- 按住 `Ctrl` → 完全交还原生光标

**没有弹簧、没有状态机、没有"有手/松手"判定、没有位置约束。**

---

## 2. 当前状态

| 项目 | 状态 |
|---|---|
| 编译 | ✅ 0 警告 0 错误 |
| 物理数学 | ✅ 自检：`measured a = 2045.0`，与 g 误差 `-0.000` |
| 无"蓄力" | ✅ 自检：抬手后速度变化 `Δvy=450.0 = g·t`，误差 `0.000` |
| 实机接管 | ✅ 已验证（钩子安装、接管、坠落、弹跳、Ctrl 还原） |
| 图标 | ✅ 已嵌入 exe，反向提取验证为蓝球+箭头 |
| 启动弹窗 | ✅ 已验证 `GetForegroundWindow == 主窗口` |
| 多显示器 | ⚠️ 代码支持，未在真实多屏环境验证 |
| 游戏/全屏 | ⚠️ Raw Input 绕不过，属已知限制 |

---

## 3. 目录结构

```
GravityCursor/
├── GravityCursor.exe      可直接双击运行（自包含单文件，62.9MB，无需装 .NET）
├── publish/               与上面同一份 exe（构建输出目录）
├── src/                   全部源码
│   ├── GravityCursor.csproj
│   ├── app.ico            应用图标（多尺寸 16–256）
│   ├── Program.cs         启动、单实例、能力自检、参数解析
│   ├── MouseHook.cs       WH_MOUSE_LL 钩子 + pt 增量重建
│   ├── PhysicsLoop.cs     240Hz 物理核心
│   ├── ScreenBounds.cs    多屏工作区地板
│   ├── State.cs           三线程共享状态
│   ├── Config.cs          配置读写
│   ├── TrayApp.cs         托盘、热键、窗口显示
│   ├── SettingsForm.cs    4 滑杆设置窗
│   ├── Win32.cs           P/Invoke
│   ├── Paths.cs           数据目录解析（支持环境变量覆盖）
│   ├── Log.cs             文件日志
│   └── SelfTest.cs        无副作用物理自检
├── tools/
│   ├── make-icon.ps1      图标生成脚本（改图标后重跑）
│   └── icon-preview.png   图标预览
├── setup/
│   ├── GravityCursor.iss  Inno Setup 安装脚本（逐用户安装）
│   └── ChineseSimplified.isl
├── dist/                  安装包输出（不入库）
├── README.md              面向使用者的说明
└── PLAN.md                设计决策与历代版本的演进记录
```

---

## 4. 运行

双击 `GravityCursor.exe`。启动后**设置窗自动弹出并置顶**，光标立刻开始受重力。

| 命令行参数 | 作用 |
|---|---|
| （无） | 正常启动，弹设置窗 |
| `--tray-only` | 不弹窗，只驻留托盘 |
| `--run-seconds N` | N 秒后自动退出（调试用） |
| `--selftest` | 不接管鼠标，只跑物理自检，结果写入数据目录 |

| 热键 | 作用 |
|---|---|
| 按住 `Ctrl` | 完全还原原生光标 |
| `Ctrl+Alt+Shift+P` | 暂停 / 恢复 |
| `Ctrl+Alt+Shift+X` | 立即退出 |

| 路径 | 内容 |
|---|---|
| `%APPDATA%\GravityCursor\config.json` | 配置 |
| `%APPDATA%\GravityCursor\gravitycursor.log` | 日志（排障第一入口） |

环境变量 `GRAVITYCURSOR_HOME` 可把上述目录重定向到任意位置（便携/测试用）。

---

## 5. 物理模型

```
水平：x  = 指针X
垂直：a  = g + k · v手          k = 抬升力度 / 10
      vy += a · dt
      y  += vy · dt
地板：y ≥ floor 时 y = floor；|vy| > 40 则 vy = -vy · e，否则 vy = 0
```

默认 `g = 2045`、`k = 2.5` → 悬停速度 `g/k = 818 px/s`。

`v手` 由钩子给的 `pt` 增量除以帧时间得到，并做一阶低通（系数 0.25，时间常数约 17ms）抑制抖动。

### 为什么不是弹簧 / 不是位移约束（历史教训，别改回去）

| 模型 | 症状 |
|---|---|
| 弹簧 `a = k·误差 − c·v + g` | 平衡点把光标钉在指针下方，静止不动 → 感受不到重力；加速度随位置乱跳 |
| 位移约束 `y += 手部位移` | 等价于手有无限大力：下落途中推不动，落地后全额生效 → 用户感知为"蓄力后一次性释放" |
| **力模型（当前）** | 手的贡献是瞬时力，与位置、是否触底完全无关 |

---

## 6. 架构与线程

```
UI 线程      Application.Run：托盘、设置窗、热键消息
钩子线程     SetWindowsHookEx(WH_MOUSE_LL) + 自建消息泵
             回调只做：pt − LastApplied → 累加 Intent；return 1 吞掉事件
物理线程     240Hz：读 Intent → 算 a → 积分 → SetCursorPos
看门狗       物理线程内：比对目标与实际位置，持续漂移判定失权
```

线程间只通过 `State` 的 `volatile` / `Interlocked` 字段通信，无锁、无分配。

---

## 7. 关键实现与踩过的坑

### 7.1 `pt` 必须做增量重建

`MSLLHOOKSTRUCT.pt` 是「以**上次提交的光标位置**为基准」算出来的绝对坐标。吞掉移动后它仍然给出"本来要去的位置"，但基准是**我们设的位置**，不是用户意图位置。

```csharp
delta = pt - LastApplied;   // 必须这样还原
Intent += delta;
```

直接把 `pt` 当跟随目标，误差会滚雪球。

### 7.2 吞掉移动后，窗口仍能收到 `WM_MOUSEMOVE`

实测：吞掉事件 + `SetCursorPos` 划过窗体 10 次 → 窗体收到 10 个 MouseMove。所以 hover、I 型光标、按钮高亮全部正常，**不需要 SendInput 回放**。

同时实测 `SetCursorPos` 不会触发钩子（hookCallsDelta=0），不存在自激。

### 7.3 `SetCursorPos` 返回值不可信

- 目标位置与当前位置相同时返回 **false**
- 鼠标捕获期间（按住左键）返回 **false**，且可能真的没移动
- 某些环境下返回 false 但光标实际已移动

**结论：绝不能因为返回值 false 就暂停物理。** 当前实现是静默重试，每 240 次失败记一条日志。

> 这条曾经导致"单击左键重力消失"：旧代码连续 5 次失败即暂停，而一次普通点击按住 100ms 在 240Hz 下就是 24 次失败。

### 7.4 启动能力自检不能用"设到原位"探测

同 7.3，设到原位必然返回 false。当前实现是先移 1px 再移回，且**失败只记日志不暂停**。

### 7.5 前台锁定

`Form.Activate()` 经常被 Windows 前台锁定策略忽略。当前实现：

```csharp
TopMost = true; TopMost = false;
Activate();
SetForegroundWindow(Handle);
```

并且显示时机推迟到消息循环启动后 150ms（构造函数里 Show 会丢激活）。

### 7.6 钩子超时

系统 `LowLevelHooksTimeout` 约 300ms，回调超时会被**静默摘钩**。所以回调里只做算术，不碰 UI、不做 IO。

### 7.7 UIPI

非管理员进程的钩子收不到发往管理员窗口（任务管理器等）的输入。看门狗检测到位置持续漂移会暂停并在 10 秒后重试，避免光标抽搐。

### 7.8 单文件发布的解压依赖

自包含单文件首次运行会解压到 `%TEMP%\.net\`。若该目录不可写会直接启动失败。受限环境下需设：

```
DOTNET_BUNDLE_EXTRACT_BASE_DIR=<可写目录>
```

### 7.9 图标缓存

替换 exe 后 Explorer 可能仍显示旧图标。**部署脚本**（不是应用本身）调用 `SHChangeNotify(SHCNE_UPDATEITEM)`；仍不刷新就按 `F5` 或重启 Explorer。

### 7.10 控制面（2026-11-24 审查后重写）

| 机制 | 行为 |
|---|---|
| 看门狗 | 在 `SetCursorPos` **之前**比较实际位置与上一拍应用位置；连续 60 拍漂移或 1 秒窗口内 30 拍漂移即暂停；`GetCursorPos` 失败也暂停 |
| 增量基准 | 提交后回读真实位置，**只用真实位置**做 `pt − Last` 的基准；未到达时把内部位置同步到真实位置但保留速度 |
| 重装 | 只有 `LastInstallUtc > 暂停时刻` 才解除受限；失败则每 10 秒重试，期间保持受限 |
| 通知 | `PhysicsLoop.OnNotice → State.Notify → TrayApp`，单一通道；暂停/恢复都刷新托盘 |
| 坐标 | `State.Last` / `State.Intent` 是加锁的 `CoordPair`，不会读到轴向撕裂 |
| 配置 | `Config.Normalize()` 在 Load/Save/Apply 时钳制越界值并记录日志 |
| 地板 | `FloorAt(x, y, offset)` 钳在显示器物理底边；`WM_DISPLAYCHANGE` 使缓存失效 |
| 自检 | 调用生产 `PhysicsCore`，9 条断言，失败返回非零退出码 |

详细修复记录见 `FIXES.md`。

---

## 8. 验证方法

```powershell
# 1) 物理自检（不接管鼠标；会写 selftest.txt，失败返回非零退出码）
.\GravityCursor.exe --selftest
Get-Content "$env:APPDATA\GravityCursor\selftest.txt"

# 2) 带轨迹的实机调试
$env:GRAVITYCURSOR_DEBUG = "1"
.\GravityCursor.exe --run-seconds 8
Get-Content "$env:APPDATA\GravityCursor\gravitycursor.log"
```

日志每 60 拍（0.25s）一行：

```
tick pos=1177,575 actual=1177,575 vy=750 ay=2045 vHand=0
```

- `ay` 应恒等于 g（手不动时）
- `vHand` 非 0 时 `ay` 应等于 `g + k·vHand`
- `pos` 与 `actual` 差值 > 2 会累计，超过 60 拍判定失权

自检输出应包含：

```
PASS  a ≡ g (手不动)  measured=2045.000 expected=2045 delta=-0.000000
PASS  悬停速度 g/k  v悬停=818px/s a=0.000
PASS  无蓄力（松手后只受 g）  Δvy=613.500 expected=613.500
```

---

## 9. 编译与发布

目标框架：**`net10.0-windows`**（.NET 8 已于 2026-11-10 结束支持）。

本机没有全局 .NET SDK；构建用的 SDK 需要安装在可写目录（本机装在用户目录或临时目录，无需管理员）：

```
.dotnet10\dotnet.exe               # 10.0.404（当前发布用，独立目录）
%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe      # 8.0.428（旧，仅作参考）
```

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
dotnet publish src\GravityCursor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish
```

改图标后需重跑 `tools\make-icon.ps1`，把生成的 `app.ico` 放到 `src\`，再重新发布。

### 安装包

需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)（本机装在 `%LOCALAPPDATA%\Programs\Inno Setup 6`）：

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" setup\GravityCursor.iss
# 产物：dist\GravityCursor-Setup-<版本>.exe（约 42MB）
```

要点：

- `PrivilegesRequired=lowest` + `{autopf}` → 装到 `%LOCALAPPDATA%\Programs\GravityCursor`，**不弹 UAC**
- 安装/卸载前 `taskkill /F /IM GravityCursor.exe`
- 开机自启写 `HKCU\...\Run`，值为 `"<app>\GravityCursor.exe" --tray-only`，卸载自动清除
- 卸载时询问是否删除 `%APPDATA%\GravityCursor`；**静默卸载不删**（用 `WizardSilent()` 判断）

---

## 10. 参数

| 参数 | 默认 | 范围 | 作用 |
|---|---|---|---|
| `Gravity` | 2045 | 0–8000 | a 里的 g |
| `HandStrength` | 25 | 0–100 | k = 值/10；悬停速度 = g/k |
| `RestitutionPct` | 45 | 0–100 | 落地回弹系数 |
| `FloorOffset` | -120 | −120–0 | 负值向下，最深到屏幕物理底边 |
| `FloorOffset` | 0 | −120–0 | 负值让光标掉到任务栏后 |
| `StartPaused` | false | — | 启动即暂停 |

调参直觉：

- 更沉 → 加 `Gravity` 或减 `HandStrength`（悬停速度变高，更难托住）
- 更省力 → 加 `HandStrength`
- 弹得更久 → 加 `RestitutionPct`

---

## 11. 已知限制

1. **游戏**：DirectInput / Raw Input 直接读设备，钩子挡不住，表现为光标不动但视角在动
2. **管理员窗口**：钩子失权，看门狗会短暂暂停
3. **杀软**：全局鼠标钩子 + 高频 SetCursorPos 属敏感组合，可能提示；源码齐全可自行编译
4. **多屏 DPI**：代码按物理像素处理，未在混合 DPI 多屏实测
5. **`v手` 是估计值**：由 `pt` 增量低通得到，高速甩动有几毫秒滞后

---

## 12. 后续可以做的

| 方向 | 说明 |
|---|---|
| 视觉层 | 挤压/拖影/落地烟尘，需要 `WS_EX_LAYERED \| WS_EX_TRANSPARENT` 的点击穿透窗口 |
| 更精确的手速 | 改用 Raw Input（`RIDEV_INPUTSINK`）读设备增量，避免依赖 `pt` 重建 |
| 多屏 DPI | 用 `MonitorFromPoint` + 每屏 DPI 换算，替代 `Screen.FromPoint` |
| 托盘状态 | 图标上叠加当前 g 的角标 |

---

## 13. 排障速查

| 现象 | 先看哪里 |
|---|---|
| 光标完全不动 | 日志里是否有 `SetCursorPos reported failure`；是否被暂停（托盘文字） |
| 重力"时有时无" | 日志里 `suspend` 次数；是否切到了管理员窗口 |
| 启动没弹窗 | 是否带了 `--tray-only`；日志里 `start args=` |
| 图标还是旧的 | 桌面按 F5 |
| 程序起不来 | 日志 `start` 是否存在；没有则多半是 `%TEMP%` 不可写（见 7.8） |
