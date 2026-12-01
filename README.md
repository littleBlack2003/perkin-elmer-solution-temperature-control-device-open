# LAMBDA 365 双比色皿变温吸收装置

![总装斜视图：左侧为竖放的温控盒，右侧为双比色皿 Holder，可见加热棒及测温探头的引线](docs/images/assembly.png)

这套装置用于 LAMBDA 365 溶液变温吸收实验。分体 CNC 比色皿架（Holder）分别承载参比和样品，两路加热棒与 PT100 连接到独立控制盒。Windows 上位机通过 USB–RS485 设置温度、显示两路温度趋势并记录 CSV。通道对应关系为 **CH1 参比，CH2 样品**。

## 查看设计

| 想查看的内容 | 入口 |
| --- | --- |
| 装配布局、正视图和俯视图 | [总装配图（A3 PDF）](docs/控制盒与Holder_总装配图.pdf) |
| 旋转总装、查看内部位置 | [通用 STEP 总装](hardware/step/控制盒与Holder_总装.step) |
| 修改零件或装配 | [SOLIDWORKS 总装](hardware/cad/公开_控制盒与Holder_总装.SLDASM) · [原生工程图](hardware/cad/公开_控制盒与Holder_总装配图.SLDDRW) |
| 加工比色皿架和外壳 | [主要加工件 STEP](hardware/step/) · [立柱工程图（PDF）](docs/立柱_V0.6_CNC件.pdf) |
| 运行或修改温控上位机 | [Windows 上位机源码](software/) |

在本地编辑 CAD 时，先下载整个仓库，保留 `hardware/cad` 下的文件在同一目录，再打开总装。原生文件使用 SOLIDWORKS 2025 保存。装配图中的 60 mm 为两单元的示意净距，实际摆放取决于样品室位置和线束长度。图中省略跨设备线束。

## 机械与电气布局

| 单元 | 当前设计 |
| --- | --- |
| 比色皿架 V0.6 | 170 × 120 × 5 mm 底板，两件相同的 CNC 立柱分别容纳比色皿。每个工位配一支 Ø4 × 40 mm 加热棒和一支 PT100。 |
| 控制盒 V0.15 | 正面以开关所在面为准，宽 100 mm。1.5 mm 钣金壳体由四个橡胶脚垫支撑，上盖通过 M3 螺钉和压铆螺母固定。 |
| 电源与温控器 | 明纬 LRS-100-24 与光测未来 TEC207D。公开 CAD 用 129 × 97 × 30 mm 简化包络表示电源安装空间，壳体底板保留设计孔位。 |
| 通讯与出线 | 中盛 ZS-USB-RS485 模块卡在 75 mm 长的 TS35/7.5 导轨上。两路加热线、两路测温线和一根 USB 线共用开关面上的 M25 六孔格兰头，余下一孔装堵头。 |

电源选型可查阅随仓库提供的[明纬 LRS-100 系列规格书](docs/LRS-100-SPEC.pdf)。加工前请按实物复核安装孔、插头和线束空间；整机可用温区和控温精度仍需实测。

## 运行上位机

上位机源码版本为 **0.6.11.10**。在 Windows 上安装 .NET 10 SDK 后，从仓库根目录运行以下命令。项目目标为 .NET 8 Windows，首次还原从 NuGet 获取 `System.IO.Ports` 8.0.0。运行程序需要 .NET 8 桌面运行时。

```powershell
dotnet build software/TecTemperatureApp.csproj -c Release
dotnet run --project software/TecTemperatureApp.csproj -c Release --no-build
```

连接 USB–RS485 转换器，在上位机中选择对应的 COM 口和控制器使用的波特率。界面可分别查看参比、样品的设定温度和实测温度，并跟踪两者的温差。

## 许可证

自有硬件设计采用 [CERN-OHL-P-2.0](LICENSES/CERN-OHL-P-2.0.txt)，上位机源码采用 [MIT](LICENSES/MIT.txt)，项目文档和总装截图采用 [CC BY 4.0](LICENSES/CC-BY-4.0.txt)。明纬规格书保留原厂权利声明。各类文件的具体范围见[许可说明](LICENSE.md)。
