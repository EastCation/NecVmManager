# NEC/PC-98 与 KT600 虚拟机管理器

本项目包含两个相互独立的 Windows 10（22H2）/ Windows 11 虚拟机管理器，均为简体中文 WPF 应用（.NET 10，`net10.0-windows`）：

| 管理器 | 模拟器后端 | 程序目录 | 虚拟机后端 |
| --- | --- | --- | --- |
| PC-98 虚拟机管理器 | Neko Project 21/W（NP21W） | `F:\PC98Manager\`（`Manager.exe` + `Runtime\np21w.exe`（32 位软件模拟）+ `Runtime\x64\np21w.exe`（64 位 WHPX 加速）） | PC-9801 / PC-9821 |
| KT600 虚拟机管理器 | MoeRain C-KT600L QEMU 分支 | `F:\KT600Manager\`（`Manager.exe` + `Runtime\qemu-system-x86_64.exe` 等） | VIA KT600 + VT8237 x86 平台 |

两个管理器共享同一套设计约束：

- 模拟器二进制、固件、ROM 与动态库集中存放在各自程序目录的 `Runtime\` 中；虚拟机目录只保存 `vm.json` 配置与虚拟磁盘映像。
- 每台虚拟机对应 `VMs\<虚拟机名>\` 目录，配置以 `vm.json` 为唯一事实来源；目录内的磁盘路径以相对路径保存，移动整个程序目录后仍可使用。
- 界面与提示均为简体中文，统一使用共享样式资源（PC-98 为蓝色主题，KT600 为青绿色主题）。
- 发布形式为框架依赖的单文件 `Manager.exe`（需要本机安装 .NET 10 Desktop Runtime / SDK），同时提供自包含单文件版本，无需安装 .NET。
- 项目通过 `<CetCompat>false</CetCompat>` 关闭 PE 的 CET 兼容标记，避免未安装最新累积更新的旧版 Windows 10 上 CoreCLR 启动即报 `0x80131506` 崩溃。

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

- 机型（PC-9801 / PC-9821 系列）、CPU 时钟倍率与速度、CPU 加速方式、扩展内存、声音板、全屏、PC-9821 IO 等设置；默认值对齐已验证可运行 Windows 2000 的 NP21W 配置（PC-9801VX、×40 倍频、128 MB、Cirrus GD5430 PCI、PC-9801-86、LGY-98）。
- 高级硬件与兼容性配置：支持 Cirrus GD5430 图形加速板（`USEGD5430` / `GD5430TYPE`，Windows 2000 推荐类型 160 即 PCI CL-GD5446）、GRCG/EGC、16 位色、PEGC 平面模式、GDC 超频、显示同步、DspClock、VRAMwait、FMgen 与 MPU-98 详细选项、FPU 类型、CPU 速度与 CPUID、`ITF_WORK` / `TIMERFIX` / `WINNTFIX` / `CONSTTSC` / `ASYNCCPU`、IDE BIOS 与读写等待、光驱异步访问/托盘命令/ECC（`USECDECC`）等。编辑窗口中的“导入 .npcfg”可直接从 NP21W 配置文件（UTF-16LE 或 UTF-8）导入上述设置；启动前会完整重建 `vm.np2cfg`，不再截断原有配置项。
- CPU 加速：每台虚拟机可选择 **WHPX 硬件加速（64 位，默认）** 或 **软件模拟（32 位，兼容模式）**。WHPX 使用 Windows Hypervisor Platform 通用 API（`WinHvPlatform.dll` / `WinHvEmulation.dll`），不需要 HAXM 等专属驱动。使用 WHPX 需要 CPU 已在 BIOS/UEFI 中开启虚拟化（VT-x / AMD-V），并在 Windows 的“启用或关闭 Windows 功能”中启用“Windows 虚拟机平台（Windows Hypervisor Platform）”。管理器启动时会检测 WHPX 是否可用；若不可用，会提示并自动改用 32 位软件模拟启动。状态栏会显示软件模拟与 WHPX 运行时的就绪/可用状态，虚拟机详情中也会显示所选加速方式。
- 存储设备：软驱 FDD1 / FDD2、IDE 硬盘 HDD1 / HDD2 / HDD4、光驱 CD3，以及 SCSI 硬盘 SCSI #0 ~ #3（`SCSIHDD0` ~ `SCSIHDD3`）的浏览、新建、清除。
- 网卡：可启用 LGY-98（`USELGY98=true`），并配置 I/O 基址（`LGY98_IO`，十六进制，默认 `10D0`）、IRQ（`LGY98IRQ`，默认 `5`）与 MAC 地址（`LGY98MAC`，6 字节，可写作 `00:00:00:00:00:01` 或 `00 00 00 00 00 01`）。配置文件按 NP21W 要求以十进制写出 I/O 基址与 IRQ，以空格分隔的十六进制字节写出 MAC。
- 新建空白磁盘映像：PC-98 1.23 MB / 1.44 MB 软盘（`.fdi` / `.fdd`）、NHD / HDI 硬盘映像（NTFS 稀疏文件，不立即占用全部空间），以及**动态 VHD / 动态 VHDX 硬盘映像**（由管理器原生生成，不依赖外部工具）。
- 动态 VHD / VHDX 支持：NP21W 通过同目录下的 `NVL.DLL` 读写动态 VHD / VHDX 映像——32 位软件模拟版使用 `Runtime\NVL.DLL`（32 位），64 位 WHPX 版使用 `Runtime\x64\NVL.DLL`（64 位）；管理器在启动挂载了 `.vhd` / `.vhdx` 的虚拟机前会检查对应版本的 `NVL.DLL` 是否存在。固定 VHD 仍可由 NP21W 内置代码读取。
- 启动前根据 `vm.json` 生成 UTF-16LE（带 BOM）的 `.np2cfg` 配置文件并传给对应版本的 `np21w.exe`；支持运行状态检测、停止进程、打开目录。
- 删除虚拟机时可选“删除整个目录 / 仅从列表移除 / 取消”。

NP21W 状态栏：随本管理器分发的 NP21W 在窗口底部内置状态栏，仅显示当前已配置/存在的设备（FDD、HDD、CD、SCSI、NET、SND），并为每个设备提供绿色空闲 / 红色活动指示灯。状态栏的 16×16 设备图标来自 [Win98SE 图标主题](https://github.com/nestoris/Win98SE)（GPL-2.0），图标像素数据以内嵌 DIB 数组形式编译进 `np21w.exe`，完整许可与来源说明见 `Runtime\licenses\LICENSE-SE98-GPL-2.0.TXT` 与 `Runtime\licenses\NOTICE-SE98-ICONS.txt`。

NP21W 未在 `Runtime` 中找到 `bios.rom` 时会使用内置 BIOS；如需自定义 BIOS，可将对应文件放入 `Runtime`。NP21W 启动时会在自身目录生成 `font.tmp`，因此 `Runtime\` 需要保持可写。

## KT600 管理器

基于 MoeRain C-KT600L（QEMU `-M kt600`）的硬件配置：

- 基本硬件：内存、CPU、TCG / WHPX 加速、传统 BIOS（`bios.bin`，适用于 Windows 2000/XP）或 32 位 UEFI（`OVMF-IA32.fd`）、标准 VGA 或 3dfx Voodoo3（`3k12sd.rom`）、SDL / GTK 显示、全屏、SDL / DirectSound / 无声、RTL8139 用户模式网卡、VT8237 MC'97 开关。
- USB 与输入设备：可开关 VT8237 USB 控制器（`-usb`，关闭时使用 `-M kt600,usb=off`），并可选启用 USB 数位板（`-device usb-tablet`，默认启用，对应参考脚本）、USB 鼠标（`-device usb-mouse`）和 USB 键盘（`-device usb-kbd`）。
- 存储：主硬盘（IDE #0）、第二硬盘（IDE #2）、光驱（IDE #1，支持 ISO / CUE / MDS 等自动识别）；通过 `Runtime\qemu-img.exe` 创建 qcow2 / VPC(VHD) / raw 映像。光驱始终以 `id=cd0` 挂载到 IDE #1，主界面支持运行中通过 HMP `change cd0 -f "..."` / `eject cd0` 实时切换与弹出光盘；未运行时修改会保存到 `vm.json`。
- 运行时控制：主界面在虚拟机运行中提供硬重启（`system_reset`）、ACPI 重启（QEMU HMP 无独立 ACPI 重启命令，等价使用 `system_reset` 发送复位）、ACPI 关机（`system_powerdown`，向客户机发送电源按钮事件）、硬关机（`quit` 并强制结束 QEMU 进程）、发送 Ctrl+Alt+Del（`sendkey ctrl-alt-delete`）以及 Monitor 窗口（可直接输入任意 HMP 命令并查看输出，支持历史记录）。ACPI 关机/重启需要客户机系统支持 ACPI 并启用相应驱动。
- 可移动设备与 USB 临时挂载（均不写入 `vm.json`，虚拟机停止后自动清除状态）：光驱 `cd0` 支持运行中切换/弹出；软驱 `floppy0` 支持运行中临时挂载、切换与弹出置空；虚拟机启用 USB 控制器时，可在运行中临时将 VHD / VHDX / qcow2 / raw / vmdk 映像挂载为 USB 存储设备（`drive_add` + `device_add usb-storage`，`id=ktusb` / `ktusbdisk`，已挂载时通过 `change ktusb -f` 热切换介质，拔出/置空使用 `device_del ktusbdisk`）；还可临时热插拔 QEMU 模拟的 USB 键盘（`usb-kbd`）、USB 鼠标（`usb-mouse`）和 USB 数位板（`usb-tablet`），已随配置启用的设备不会重复挂载。当前 `Runtime` 的 QEMU 构建未包含 `usb-host`（libusb），因此暂不支持宿主物理 USB 设备直通。
- VT8237 内置 SATA：VT8237 南桥自带 VT6420 双口 SATA 控制器（`id=sata`，机器选项 `sata=on/off`），端口 `sata.0` / `sata.1` 各可挂载一块硬盘（`-drive if=none,id=vsataN,...` + `-device ide-hd,drive=vsataN,bus=sata.N`），对应参考脚本中 `data.vhd` 挂载到 `sata.0` 的方式。
- 日期与时间（RTC）：`-rtc base=utc|localtime|<yyyy-MM-ddTHH:mm:ss>,clock=host|rt|vm,driftfix=slew|none`，支持使用宿主本地时间 / UTC，或指定客户机启动时的固定日期时间（例如 `2001-10-25 12:00:00`），并可选择时钟源与漂移修正。
- ACPI 电池：`-device battery,charge=N,charging=on|off`，运行时可通过本机 HMP 监控口实时执行 `change battery on|off|0-100`，主界面会显示最新电量与充电状态。
- Hayes 调制解调器：`-device hayes-modem,attach=COM1~COM4`（内置 PPP / Slirp）。
- Roland MPU-401 MIDI 接口：`-device mpu401,output=N`（ISA 0x330 / IRQ5，输出到宿主 WinMM MIDI 设备，默认编号 0）。
- Silicon Image SiI3114 四口 SATA 控制器（额外扩展，独立于 VT8237 内置 SATA）：`-device sii3114,id=sata2[,romfile=...]`，端口 `sata2.0` ~ `sata2.3` 各可挂载一块 SATA 硬盘（qcow2 / VPC / raw），支持指定自备启动 ROM（例如 `b5500.bin`）。选择或填写外部 ROM 文件时会自动复制到 `Runtime\` 目录作为全局 ROM 使用，配置中只保存文件名，所有虚拟机共用。
- 额外高级参数可追加到 QEMU 命令行末尾。
- QEMU 标准输出/错误重定向到虚拟机目录下的 `qemu.log`，启动失败时可从主界面查看日志末尾；停止时优先通过监控口发送 `quit` 优雅退出，超时后强制结束进程。

### 非 ASCII 路径处理

该 QEMU 分支在 Windows 上按 ANSI 代码页解析命令行参数，含中文的磁盘路径会打不开文件。管理器通过 `QemuAlias` 在 `<程序目录>\.aliases\<hash>\` 下为每台虚拟机创建纯 ASCII 的目录联接（junction），命令行只使用 ASCII 路径；虚拟机目录内的磁盘、以及名称或路径含非 ASCII 字符的外部映像文件均可正常使用。通过 HMP 监控口命令（`change`、`drive_add` 等）操作运行时介质时，含非 ASCII 字符、空格或逗号的路径也会自动转换成不含特殊字符的 ASCII 别名链接。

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

- NP21W：`Runtime\licenses\` 下包含 NP21W 及各第三方组件（fmgen、MAME、TGUI9680、Zlib、WHPX 后端等）的许可文件；状态栏使用的 Win98SE 图标遵循 GPL-2.0（见 `Runtime\licenses\LICENSE-SE98-GPL-2.0.TXT`、`Runtime\licenses\NOTICE-SE98-ICONS.txt`）。WHPX 后端许可见 `Runtime\licenses\LICENSE-WHPX.txt`。
- NVL.DLL（动态 VHD / VHDX 支持）：`Runtime\NVL.DLL`（32 位）与 `Runtime\x64\NVL.DLL`（64 位）来自 <https://euee.web.fc2.com/tool/np21wnvl.html>，版权归原作者所有；原始压缩包未附带单独许可证文本，说明见 `Runtime\licenses\NVL-README.txt`。
- QEMU（MoeRain C-KT600L 分支）：`Runtime\COPYING`、`Runtime\LICENSE` 以及 `Runtime\pc-bios` 等目录中的相关许可；`bios.bin`、`OVMF-IA32.fd`、`3k12sd.rom` 等固件/ROM 同样受其原始许可约束。

管理器源码仓库不包含上述模拟器二进制与固件。可执行文件与模拟器运行时以 GitHub Releases 附件形式发布：

- **PC-98 Manager Release**：框架依赖单文件 `Manager.exe`（PC-98 管理器）。
- **NP21W Release**：带状态栏与 NVL 支持的 32 位软件模拟版 `np21w.exe`、64 位 WHPX 加速版 `np21w.exe`（`ReleaseWHPX|x64` 构建，位于 `Runtime\x64\`）、32/64 位 `NVL.DLL` 及许可说明。
- **NP21W 源码**：另见 NP21W 源码仓库（基于 Neko Project 21/W `ver.0.86 rev.108`，含状态栏实现、WHPX 后端与 SE98 图标许可）。
