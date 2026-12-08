# LiteClean（轻清）— 低占用轻量级系统与应用缓存清理工具

专为 Windows 打造的纯原生超轻量缓存清理小工具：基于 Windows 系统内置 `.NET Framework 4.8` 编译为单一绿色可执行文件，**无需安装额外运行库、不写臃肿依赖、托盘驻留极低内存、空闲 0% CPU**。

## 下载使用（绿色免安装）

- **单文件直链下载**：[LiteClean.exe](https://github.com/L1ngYueSheng/LiteClean/releases/latest/download/LiteClean.exe)
- **便携压缩包**：[LiteClean-v1.0.0-portable.zip](https://github.com/L1ngYueSheng/LiteClean/releases/latest/download/LiteClean-v1.0.0-portable.zip)
- **全部发行版（Releases）**：https://github.com/L1ngYueSheng/LiteClean/releases

---

## 核心特性

1. **极致轻量化与低占用**
   - 单文件 `LiteClean.exe` 体积不足 100 KB，绿色便携运行。
   - **主窗口按需销毁**：关闭窗口回到系统托盘时彻底 `Dispose` UI 资源，仅保留极轻量的托盘宿主与定时器，并自动调用 `GC.Collect` + `SetProcessWorkingSetSize` 裁剪内存工作集。
   - **Win32 原生低分配遍历**：底层通过 `FindFirstFileW` / `FindNextFileW` 直接读取文件大小与修改时间，避免海量托管对象分配。

2. **全覆盖三类清理范围**
   - **Windows 系统缓存（10 项）**：用户临时文件（TEMP）、系统临时文件、缩略图与图标缓存、DirectX / NVIDIA / AMD / Intel 着色器缓存、错误报告（WER）与崩溃转储、DNS 解析缓存、Windows 更新下载缓存、传递优化缓存、Prefetch 预读取缓存、回收站。
   - **常见应用缓存（10 项，安全过滤）**：Edge、Chrome、Firefox、Brave/Vivaldi/Opera、微信（仅 `cef_cache`/`xweb`/`FileStorage\Cache`，绝不触碰聊天记录与收发文件）、QQ/QQNT/TIM 缓存、钉钉/飞书、VS Code/Cursor、开发包缓存（npm/pip/NuGet/Yarn）、Steam/Discord 网页缓存。
   - **自定义清理规则**：支持添加任意目标目录、环境变量路径、通配符过滤（如 `*.tmp;*.log`）、保留最近 N 天文件、是否包含子目录。

3. **安全防误删机制**
   - 自动跳过被系统或应用占用的文件，不报错不崩溃。
   - 跳过符号链接/联接点（Reparse Point），防止跨目录穿透删除。
   - 内置高危目录拦截（禁止选择盘符根目录、`Windows`、`System32`、`Program Files`、桌面、我的文档等）。
   - 支持**全局排除白名单**与**先移入回收站**安全模式。

4. **托盘快捷与后台定时自动清理**
   - 托盘右键支持一键清理勾选项、仅清系统缓存、仅清应用缓存、仅清自定义规则、开机静默自启。
   - 定时清理支持设置间隔（1/3/6/12/24 小时）与体积阈值（仅待清理缓存大于设定 MB 时才自动清理），且自动跳过最近 10 分钟内修改的文件。

5. **独立「内存优化助手」**
   - 独立浅色弹窗实时显示系统物理内存与虚拟内存（总内存、可用内存、使用率）。
   - 支持一键释放空闲进程工作集内存（管理员模式下可同时清理系统待机缓存列表）。
   - 支持开启后台内存自动清理（可自定义物理内存使用率阈值 50%–95%），支持从主界面工具栏或托盘菜单独立打开。

---

## 命令行静默参数

可用于任务计划或脚本调用（执行完自动退出，不常驻托盘）：

| 参数 | 作用 |
| --- | --- |
| `LiteClean.exe` | 打开图形界面 |
| `LiteClean.exe --tray` | 静默启动并驻留系统托盘 |
| `LiteClean.exe --scan` | 只读扫描全部规则并输出占用体积 |
| `LiteClean.exe --clean` | 清理当前已勾选的缓存规则 |
| `LiteClean.exe --clean-system` | 仅清理已启用的系统缓存 |
| `LiteClean.exe --clean-app` | 仅清理已启用的应用缓存 |
| `LiteClean.exe --clean-custom` | 仅清理已启用的自定义规则 |
| `LiteClean.exe --clean-all` | 清理全部已启用规则 |
| `LiteClean.exe --optimize-mem` | 独立执行内存优化并输出前后对比 |

---

## 编译方式

在当前目录运行以下命令即可重新编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
