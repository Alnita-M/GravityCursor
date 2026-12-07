# 重力光标 GravityCursor

让 **Windows 的真实鼠标光标**受重力。

> **下载**：[Releases](https://github.com/Alnita-M/GravityCursor/releases/latest)
> - **安装版** `GravityCursor-Setup-0.6.0.exe`：逐用户安装，**不需要管理员权限**，带开始菜单 / 可选桌面快捷方式 / 卸载项，可选开机自启
> - **免安装版** `GravityCursor.exe`：自包含单文件，约 47MB，双击即用

## 物理模型

```
水平：x = 指针位置                        // 直接跟手，零滞后
垂直：a = g + k · v手                    // k = 抬升力度 / 10
      vy += a · dt
      y  += vy · dt
地板：按恢复系数反弹，速度归零后静止
```

| 鼠标状态 | v手 | 加速度 | 表现 |
|---|---|---|---|
| 不动 | 0 | **a ≡ g** | 纯自由落体 |
| 向上慢移 | −818 | 0 | **恰好悬停**（`v悬停 = g/k`） |
| 向上快移 | −1200 | −955 | 真正被托起来 |
| 向下移动 | +800 | +4045 | 加速坠落 |

**关键：手的贡献是实时的力，不是位移。** 所以不存在“下落时把力存起来、落地后一次性释放”的现象。

## 自检（`--selftest`）

```
PASS  a ≡ g (手不动)  measured=2045.000 expected=2045 delta=-0.000000
PASS  悬停速度 g/k  v悬停=818px/s a=0.000
PASS  快速上扫产生负加速度  a(-1200)=-955.0
PASS  无蓄力（松手后只受 g）  Δvy=613.500 expected=613.500
```

第 3 条就是「不存在储存」的证明：抬手结束后，速度变化严格等于之后的 `g·t`。

## 操作

| 操作 | 行为 |
|---|---|
| **启动** | 设置窗口**直接弹出并置顶**（不是只留托盘） |
| 移动鼠标 | 水平即时跟随；垂直按手的速度实时加力 |
| 向上快速扫 | 对抗重力、把光标托起来；慢到 `g/k` 速时正好悬停 |
| 松手不动 | `a ≡ g`，自由下落，触底弹跳 |
| **按住 `Ctrl`** | **完全交还原生光标**（零延迟零偏移），松开后从当前位置继续受重力 |
| `Ctrl+Alt+Shift+P` | 暂停 / 恢复 |
| `Ctrl+Alt+Shift+X` | 立即退出 |
| 双击托盘 | 重新打开设置窗 |
| 关闭设置窗 | 隐藏到托盘，物理继续运行 |

> 如果热键被其它程序占用，启动时会弹气泡提示，托盘菜单里也会显示「热键：退出热键被占用」；此时请用托盘菜单退出。

命令行：`--tray-only` 启动时不弹窗，只驻留托盘。

## 设置（4 个滑杆 + 1 个开关）

| 控件 | 范围 | 作用 |
|---|---|---|
| 重力加速度 | 0–8000 px/s² | 直接就是 a 里的 g |
| 抬升力度 | 0–10 | k = 值/10 |
| 弹性 | 0–1 | 落地回弹系数 |
| 地板偏移 | -120–0 px | 0 = 任务栏之上；负值向下，最深到显示器物理底边 |
| **启用重力** | 勾选 / 取消 | 取消后物理完全停止，光标恢复原生行为（等同热键暂停） |

默认：g = 2045、力度 2.5、弹性 0.45、地板偏移 -120（最深）→ 悬停速度 818 px/s。

想更沉：加**重力**或减**力度**（悬停速度随之变高，更难托住）。

## 配置

`%APPDATA%\GravityCursor\config.json`

```json
{
  "Gravity": 2045,
  "RestitutionPct": 45,
  "FloorOffset": -120,
  "HandStrength": 25,
  "StartPaused": false
}
```

## 为什么不是弹簧

弹簧模型（`a = k·误差 − c·v + g`）有两个致命问题：

1. **平衡点会把光标钉在指针下方**，静止时不动 → 感受不到重力
2. 加速度随位置和速度乱跳，不是恒定的 g

而位置约束模型（`y += 手部位移`）等价于手有无限大的力：下落途中推不动，落地后同样的推力全额生效 → 就是「蓄力」的错觉。

现在的力模型：`a = g + k·v手`，任何时刻都与鼠标状态一一对应。

## 已知限制

- **游戏**：DirectInput / Raw Input 直接读设备，钩子绕不过
- **管理员窗口**（任务管理器等）：非管理员钩子收不到输入，看门狗短暂暂停并在 10 秒后重试
- **杀软**：全局鼠标钩子 + 高频 SetCursorPos 可能被提示
- **多显示器**：地板随光标所在屏幕切换
- **安全桌面**（UAC / Ctrl+Alt+Del）：天然不受影响
- `v手` 由 `pt` 增量平滑估计（低通 0.25），高速甩动时会有几毫秒的估计延迟

## 源码

```
src/
├── Program.cs        启动、单实例、能力自检、参数解析
├── MouseHook.cs      WH_MOUSE_LL + pt 增量重建 + 安装时间
├── PhysicsCore.cs    纯物理：a = g + k·v手、积分与反弹（生产与自检共用）
├── PhysicsLoop.cs    240Hz 循环：控制面、看门狗、地板、提交位置
├── Coord.cs          加锁坐标对（防轴向撕裂）
├── ScreenBounds.cs   多屏工作区地板 + 显示变化失效
├── State.cs          三线程共享状态
├── Config.cs         配置持久化 + 越界钳制
├── TrayApp.cs        托盘、热键、状态刷新、启动弹窗
├── SettingsForm.cs   4 滑杆 + 启用重力开关
├── Win32.cs          P/Invoke
├── Log.cs / Paths.cs 日志轮转与数据目录
└── SelfTest.cs       9 条断言，失败返回非零（--selftest）
```

编译：

```powershell
dotnet publish src/GravityCursor.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish
```

打包安装程序（需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)）：

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" setup\GravityCursor.iss
# 产物：dist\GravityCursor-Setup-<版本>.exe
```

安装包行为：安装到 `%LOCALAPPDATA%\Programs\GravityCursor`，写入当前用户卸载项；安装/卸载前自动结束正在运行的实例；卸载时交互式询问是否删除配置（静默卸载保留配置）。

## 许可证

[MIT](LICENSE) © 2026 Alnita-M
