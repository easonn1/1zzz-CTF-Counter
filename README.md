<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="src/Assets/badge-transparent.png">
    <img src="src/Assets/hanlu-light.png" width="100" alt="1zzz 寒露金菊徽章">
  </picture>
</p>

<h1 align="center">1zzz · CTF 计数器</h1>

<p align="center">寒露版 · Windows 桌面悬浮球 · 本地 SQLite 存储</p>
<p align="center">
  <a href="https://github.com/easonn1/1zzz-CTF-Counter/releases/download/v0.9.7/1zzzCTF-0.9.7-win-x64.zip"><b>下载 Windows x64 版</b></a> ·
  <a href="https://github.com/easonn1/1zzz-CTF-Counter/releases/tag/v0.9.7">v0.9.7 发布说明</a> ·
  <a href="https://github.com/easonn1/1zzz-CTF-Counter/releases/download/v0.9.7/SHA256SUMS.txt">SHA-256 校验值</a>
</p>
<p align="center">
  <a href="#一次记下整套题">批量记题</a> ·
  <a href="#收起窗口继续计时">课程计时</a> ·
  <a href="#回看工具练习">工具学习</a> ·
  <a href="#从源码运行">从源码运行</a>
</p>

刚打完比赛，想记下今天做的 10 道取证题？填一次比赛名，选题型和数量就能保存。平时学课时，把窗口收成一颗悬浮球，随时看计时、暂停或继续。记录保存在电脑上，无需登录。

**首次使用**请安装 [.NET 10 桌面运行时（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)，将 ZIP 完整解压到同一个目录，双击 `1zzzCTF.exe`。请保留旁边的 DLL 和配置文件。

[![刷题首页，查看五个方向的进度、累计解题数和一周记录](docs/images/challenges.png)](docs/images/challenges.png)

> 截图均使用示例数据。首次正常启动时，题目和课程列表为空。想先体验，可用 `--demo` 启动，演示记录在退出后清空。

## 一次记下整套题

1. 打开「刷题记录 → 记录题目」，输入比赛名，例如「美亚杯」。
2. 选 **Misc → 取证**，数量填 **10**。也可以细分成计算机、手机或内存取证，或粘贴题名清单，每行一道。
3. 点「记下 10 道，继续录入」。下一批沿用比赛和题型，自动接着编号。每批最多 500 道。

| 录入时选数量 | 记错后撤销 |
| :---: | :---: |
| [![选择取证大类和 10 道题](docs/images/batch.png)](docs/images/batch.png) | [![查看批量操作涉及的题目](docs/images/history.png)](docs/images/history.png) |
| 滚轮切换方向、题型和日期，补录可选日历 | 打开「历史」，核对操作详情，按最新到最早依次撤销 |

**只错了一道？** 点击题名单独编辑。撤销批量录入会移除整批及关联的工具使用记录。已撤销的操作可查看，不能重做。计时中或已暂停时，先结束本次学习再撤销。

支持 Pwn、Reverse、Crypto、Misc、Web 五个方向。左栏滚轮切换方向，右侧按题型、难度和完成状态筛选。点「管理题型分支」可添加自己的分类。

## 收起窗口，继续计时

[![课程学习界面，查看本周投入、今日目标和课程列表](docs/images/courses.png)](docs/images/courses.png)

点「新课程」填名称，选中后开始计时。长按左侧课程名就能上下拖动排序。已经学完的内容可直接「录入时长」，也可以补记过去某一天。

| 金菊 · 默认 | 晨露 · 浅色 | 计时中的悬浮卡 |
| :---: | :---: | :---: |
| ![深色金菊悬浮球](docs/images/dark.png) | ![白底晨露悬浮球](docs/images/light.png) | ![悬浮卡显示课程、时间和暂停按钮](docs/images/timer.png) |

- 单击悬浮球展开或收起主窗口。拖到屏幕边缘会自动缩成窄条，鼠标移上去即可展开。
- 学习时可从悬浮卡暂停或继续，右键结束本次学习。锁屏和休眠时自动暂停。重新打开后，未结束的计时默认暂停。
- 运行中每 30 秒保存一次计时恢复点。异常退出可能丢失最后一次保存后的计时。点「结束」才计入统计。
- 主窗口按 `Ctrl+1` 看刷题，按 `Ctrl+2` 看课程。要完全退出，请右键托盘图标选择「退出」。

<details>
<summary>切换寒露徽章或换成自己的图片</summary>

点击左上角头像，选择「金菊」或「晨露」，也可以导入本地图片。两款徽章共用暗色界面，刷题页用菊金色，课程页用露蓝色。头像、悬浮球、托盘和指向此程序的桌面快捷方式会同步更新。

![寒露双款徽章与自定义图片入口](docs/images/badges.png)

</details>

## 回看工具练习

工具库预置 274 个学习条目，也可以自己添加。记录题目时勾选工具，同一道题中每个工具只计一次。单独练习时，选中工具点「记录一次使用」，写下这次学到的内容。

**使用次数和掌握进度分开记录。** 例如下图中，FTK Imager 已实践 5 次，进入「常用」阶段。50% 的学习进度来自个人自评，可以随时修改。工具库只记录学习情况，不下载或运行这些工具。

[![工具学习页，展示使用次数、实践阶段和自评进度](docs/images/tools.png)](docs/images/tools.png)

## 备份、迁移与更新

| 想做什么 | 操作 |
| --- | --- |
| 整理学习周报 | 从刷题页导出筛选后的题目 CSV，或从课程页导出学习记录 CSV。工具页也可导出进度表 |
| 备份全部正式记录 | 结束计时，打开「导出」，保存 JSON。包含题目、题型、工具、使用日志、课程和学习记录 |
| 连同图标、排序和操作历史一起换电脑 | 从托盘退出程序，复制整个 `%USERPROFILE%\.1zzzCTF` 目录。目标电脑已有数据时先单独备份 |
| 更新应用 | 退出后替换程序文件，保留上述数据目录。数据库升级和恢复前会自动备份到其中的 `backups` |

**从 JSON 恢复会替换当前记录。** 旧备份缺少课程时，现有课程也会被清空。恢复前的操作历史仍可查看，但不能越过恢复时间点撤销。JSON 不含历史、图标、偏好或进行中的计时。

## 从源码运行

在 Windows x64 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，在项目根目录打开 PowerShell。

```powershell
dotnet run --project src/OneZzz.csproj -- --demo
dotnet run --project src/OneZzz.csproj
```

第一行打开演示版，第二行打开正式档案。只需运行其中一行。构建和测试输出统一放在 `tmp/`。

<details>
<summary>编译和验证</summary>

```powershell
dotnet publish src/OneZzz.csproj -c Release -r win-x64 --self-contained false -p:DebugType=None -o tmp/publish
foreach ($suite in 'checks','checks-paths','checks-study','checks-history','checks-icons','checks-ui') {
    dotnet run --project $suite -c Release
    if ($LASTEXITCODE) { throw "$suite failed" }
}
```

[Windows 自动检查](https://github.com/easonn1/1zzz-CTF-Counter/actions/workflows/windows.yml) 编译应用和界面测试，运行存储、迁移、课程、历史和图标检查。`checks-ui` 需要可交互的 Windows 桌面，在本机运行并生成界面截图。

</details>

## 许可证

代码采用 [MIT](LICENSE)。**1zzz「二十四节气新绘 · 寒露」徽章单独保留版权**，详见[素材说明](src/Assets/NOTICE.md)。
