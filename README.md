# NEC/PC-98 与 KT600 虚拟机管理器

本项目包含两个相互独立的 Windows 11 虚拟机管理器，均为简体中文 WPF 应用（.NET 10，`net10.0-windows`）：

| 管理器 | 模拟器后端 | 程序目录 | 虚拟机后端 |
| --- | --- | --- | --- |
| PC-98 虚拟机管理器 | Neko Project 21/W（NP21W） | `F:\PC98Manager\`（`Manager.exe` + `Runtime\np21w.exe`） | PC-9801 / PC-9821 |
| KT600 虚拟机管理器 | MoeRain C-KT600L QEMU 分支 | `F:\KT600Manager\`（`Manager.exe` + `Runtime\qemu-system-x86_64.exe` 等） | VIA KT600 + VT8237 x86 平台 |

两个管理器共享同一套设计约束：

- 模拟器二进制、固件、ROM 与动态库集中存放在各自程序目录的 `Runtime\` 中；虚拟机目录只保存 `vm.json` 配置与虚拟磁盘映像。
- 每台虚拟机对应 `VMs\<虚拟机名>\` 目录，配置以 `vm.json` 为唯一事实来源；目录内的磁盘路径以相对路径保存，移动整个程序目录后仍可使用。
- 界面与提示均为简体中文，统一使用共享样式资源（PC-98 为蓝色主题，KT600 为青绿色主题）。
- 发布形式为框架依赖的单文件 `Manager.exe`（需要本机安装 .NET 10 Desktop Runtime / SDK）。

## 源码结构

```
src/
  Pc98Manager/            PC-98 虚拟机管理器
    Models/               Pc98Vm、VmItem
    Services/             AppPaths、VmStore、Np21Config、DiskImageService、Pc98Launcher、PathUtil
    MainWindow / EditVmWindow / NewDiskWindow
  Kt600Manager/           KT600 虚拟机管理器
    Models/               Kt600Vm（含 SataDiskConfig）、VmItem
    Services/             AppPaths、VmStore、QemuOptions、QemuLauncher、QemuImageService、QemuAlias、PathUtil
    MainWindow / EditVmWindow / NewDiskWindow
```

## PC-98 管理器

- 机型（PC-9801 / PC-9821 系列）、CPU 时钟倍率、扩展内存、声音板、全屏、PC-9821 IO 等设置。
- 软驱 FDD1 / FDD2、硬盘 HDD1 / HDD2 / HDD4、光驱 CD3 的浏览、新建、清除。
- 新建空白磁盘映像：PC-98 1.23 MB / 1.44 MB 软盘（`.fdi` / `.fdd`）、NHD / HDI 硬盘映像（NTFS 稀疏文件，不立即占用全部空间）。
- 启动前根据 `vm.json` 生成 UTF-16LE（带 BOM）的 `.np2cfg` 配置文件并传给 `np21w.exe`；支持运行状态检测、停止进程、打开目录。
- 删除虚拟机时可选“删除整个目录 / 仅从列表移除 / 取消”。

NP21W 未在 `Runtime` 中找到 `bios.rom` 时会使用内置 BIOS；如需自定义 BIOS，可将对应文件放入 `Runtime`。NP21W 启动时会在自身目录生成 `font.tmp`，因此 `Runtime\` 需要保持可写。

## KT600 管理器

基于 MoeRain C-KT600L（QEMU `-M kt600`）的硬件配置：

- 基本硬件：内存、CPU、TCG / WHPX 加速、传统 BIOS（`bios.bin`，适用于 Windows 2000/XP）或 32 位 UEFI（`OVMF-IA32.fd`）、标准 VGA 或 3dfx Voodoo3（`3k12sd.rom`）、SDL / GTK 显示、全屏、SDL / DirectSound / 无声、RTL8139 用户模式网卡、VT8237 MC'97 开关。
- USB 与输入设备：可开关 VT8237 USB 控制器（`-usb`，关闭时使用 `-M kt600,usb=off`），并可选启用 USB 数位板（`-device usb-tablet`，默认启用，对应参考脚本）、USB 鼠标（`-device usb-mouse`）和 USB 键盘（`-device usb-kbd`）。
- 存储：主硬盘（IDE #0）、第二硬盘（IDE #2）、光驱（IDE #1，支持 ISO / CUE / MDS 等自动识别）；通过 `Runtime\qemu-img.exe` 创建 qcow2 / VPC(VHD) / raw 映像。光驱始终以 `id=cd0` 挂载到 IDE #1，主界面支持运行中通过 HMP `change cd0 -f "..."` / `eject cd0` 实时切换与弹出光盘；未运行时修改会保存到 `vm.json`。
- VT8237 内置 SATA：VT8237 南桥自带 VT6420 双口 SATA 控制器（`id=sata`，机器选项 `sata=on/off`），端口 `sata.0` / `sata.1` 各可挂载一块硬盘（`-drive if=none,id=vsataN,...` + `-device ide-hd,drive=vsataN,bus=sata.N`），对应参考脚本中 `data.vhd` 挂载到 `sata.0` 的方式。
- 日期与时间（RTC）：`-rtc base=utc|localtime|<yyyy-MM-ddTHH:mm:ss>,clock=host|rt|vm,driftfix=slew|none`，支持使用宿主本地时间 / UTC，或指定客户机启动时的固定日期时间（例如 `2001-10-25 12:00:00`），并可选择时钟源与漂移修正。
- ACPI 电池：`-device battery,charge=N,charging=on|off`，运行时可通过本机 HMP 监控口实时执行 `change battery on|off|0-100`，主界面会显示最新电量与充电状态。
- Hayes 调制解调器：`-device hayes-modem,attach=COM1~COM4`（内置 PPP / Slirp）。
- Roland MPU-401 MIDI 接口：`-device mpu401,output=N`（ISA 0x330 / IRQ5，输出到宿主 WinMM MIDI 设备，默认编号 0）。
- Silicon Image SiI3114 四口 SATA 控制器（额外扩展，独立于 VT8237 内置 SATA）：`-device sii3114,id=sata2[,romfile=...]`，端口 `sata2.0` ~ `sata2.3` 各可挂载一块 SATA 硬盘（qcow2 / VPC / raw），支持指定自备启动 ROM（例如 `b5500.bin`）。
- 额外高级参数可追加到 QEMU 命令行末尾。
- QEMU 标准输出/错误重定向到虚拟机目录下的 `qemu.log`，启动失败时可从主界面查看日志末尾；停止时优先通过监控口发送 `quit` 优雅退出，超时后强制结束进程。

### 非 ASCII 路径处理

该 QEMU 分支在 Windows 上按 ANSI 代码页解析命令行参数，含中文的磁盘路径会打不开文件。管理器通过 `QemuAlias` 在 `<程序目录>\.aliases\<hash>\` 下为每台虚拟机创建纯 ASCII 的目录联接（junction），命令行只使用 ASCII 路径；虚拟机目录内的磁盘、以及名称或路径含非 ASCII 字符的外部映像文件均可正常使用。

## 构建与发布

需要 Windows 10/11 与 .NET 10 SDK。

```powershell
# 构建
dotnet build src\Pc98Manager\Pc98Manager.csproj -c Release
dotnet build src\Kt600Manager\Kt600Manager.csproj -c Release

# 发布框架依赖单文件 Manager.exe
dotnet publish src\Pc98Manager\Pc98Manager.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish\pc98
dotnet publish src\Kt600Manager\Kt600Manager.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish\kt600
```

将生成的 `Manager.exe` 分别复制到 `PC98Manager\` 与 `KT600Manager\` 程序目录即可（`Runtime\` 需另行准备对应模拟器文件）。如需在未安装 .NET 10 运行时的机器上运行，可改用 `--self-contained true` 发布（体积会显著增大）。

## 运行时文件与许可

管理器源码采用 MIT 许可证（见 `LICENSE`）。两个 `Runtime` 目录中的模拟器与固件属于各自项目，遵循其自带许可：

- NP21W：`Runtime\licenses\` 下包含 NP21W 及各第三方组件（fmgen、MAME、TGUI9680、Zlib 等）的许可文件。
- QEMU（MoeRain C-KT600L 分支）：`Runtime\COPYING`、`Runtime\LICENSE` 以及 `Runtime\pc-bios` 等目录中的相关许可；`bios.bin`、`OVMF-IA32.fd`、`3k12sd.rom` 等固件/ROM 同样受其原始许可约束。

管理器源码仓库不包含上述模拟器二进制与固件。
