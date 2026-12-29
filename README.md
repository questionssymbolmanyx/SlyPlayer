# Sly Player · 可操作斯莱

[下载安装包 v1.0.0](https://github.com/questionssymbolmanyx/SlyPlayer/releases/download/v1.0.0/SlyPlayer-1.0.0.zip) · [安装说明](#安装) · [完整出招表](docs/guide.txt)

Sly Player 是《空洞骑士：丝之歌》的角色模组，基于 [KnightInSilkSong](https://github.com/MCXGK3/KnightInSilkSong)。安装后可以在大黄蜂、小骑士和斯莱之间切换。

斯莱的动作参考了《空洞骑士》神居的那场战斗。地面三连斩的前两刀是前踏和回扫，到了第三刀，斯莱会连人带刀一起转起来。趁他还在空中旋转，按 **S＋I** 就能接下坠横扫，整套连招不耗蓝。

按 **F7** 可以切换到狂暴状态。按住 **J**，配合方向键飞行。斯莱可以从墙面、地面和天花板上蹬出，接近敌人时会自动减速并使出电锯斩。再按一次 F7 回到常态。

## 安装

适用于 Windows 版《空洞骑士：丝之歌》。已经能按 **F5** 切换到小骑士的玩家，从第 2 步开始即可。

1. 安装 [KnightInSilkSong 0.6.7](https://thunderstore.io/c/hollow-knight-silksong/p/shownyoung/KnightInSilksong/v/0.6.7/) 和它的[三个前置模组](https://thunderstore.io/c/hollow-knight-silksong/p/shownyoung/KnightInSilksong/v/0.6.7/required)（BepInExPack Silksong、I18N、SilksongPrepatcher）。进入存档，按 F5 确认小骑士能正常使用。
2. 退出游戏，从 [Releases](https://github.com/questionssymbolmanyx/SlyPlayer/releases/tag/v1.0.0) 下载 **`SlyPlayer-1.0.0.zip`** 并解压。`Source code` 是源码，不含编译好的插件。
3. 将解压得到的 `BepInEx` 文件夹合并到小骑士所在的目录，保留已有插件。
   - **手动安装**　在 Steam 中右键游戏，选择「管理 → 浏览本地文件」。将 `BepInEx` 放在 `Hollow Knight Silksong.exe` 旁边。
   - **r2modman**　选择已安装小骑士的配置，依次打开 Settings → All → Browse profile folder，将 `BepInEx` 放入该目录。之后从同一配置启动游戏。
4. 进入存档，等角色站稳，松开攻击键，按 **F6** 切换到斯莱。再按 F6 切回小骑士，按 F5 切回大黄蜂。

如果 F5 正常、F6 没有反应，请检查插件路径是否为 `BepInEx/plugins/SlyPlayer/SlyPlayer.dll`。解压时容易多套一层 `BepInEx` 或压缩包同名文件夹。包内的 Python 脚本仅用于调整设置和分析日志，游玩时无需安装 Python。

## 常用操作

下表用 J 表示攻击键，W、S 分别表示上、下。改过键位时按游戏内的绑定操作。I 对应键盘上的字母 I。剑技等能力需要先在游戏中解锁。

| 按键 | 动作 |
| --- | --- |
| 地面连按三次 J | 前踏斩、回扫、起跳旋斩 |
| 空中 J | 正反手交替挥刀，可左右移动 |
| W＋J、空中 S＋J | 上劈、下劈。下劈命中可反弹的目标时弹起 |
| 按住 J 蓄满后松开 | 大斩。冲刺途中松开则使出冲刺斩 |
| 蓄满后按住 W，松开 J | 旋风斩。按住 W 上升，旋转期间再点两次 J 可延长至 1.25 秒 |
| I | 架刀弹反。成功后自动转向敌人，用大斩反击 |
| W＋I | 电锯斩，最多命中三次，期间可缓慢移动 |
| S＋I | 下坠斩。地面使用时先起跳，空中使用时直接下刺，落地横扫 |
| 地面 T | 后撤 |

I 系招式每次消耗 33 蓝，装备法术扭曲者时消耗 24 蓝，命中不回蓝。只有平砍第三刀接下坠斩免去这次消耗。用 W＋I 起手再接 S＋I，两招分别扣蓝。

## 问题反馈

遇到出招或判定异常时，可以按 **F8** 标记当时的战斗记录。在 [Issues](https://github.com/questionssymbolmanyx/SlyPlayer/issues) 反馈时，请附上房间名、按键顺序和标记附近的日志片段。

记录默认保存在本机的 `%LOCALAPPDATA%\SilksongProfiles\SlyCombat`。按 F9 显示或隐藏面板，按 F10 开关记录。需要调整手感时，退出游戏后打开安装包里的「斯莱记录设置.pyw」。

[操作说明和伤害表](docs/guide.txt) · [神居招式对照](docs/mapping.txt) · [手感参数](docs/斯莱手感参数表.txt) · [实战记录与复盘](docs/debug.txt)

感谢 MCXGK3 制作的 [KnightInSilkSong](https://github.com/MCXGK3/KnightInSilkSong)。原作及角色归 Team Cherry 所有。

<details>
<summary>自己编译模组</summary>

## 从源码构建

开发环境使用 Windows、Python 3.12、.NET SDK 9、.NET 8 运行时和 Node.js 24。游戏中需已安装上述依赖。`BepInEx/plugins/KnightInSilkSong/` 下应有 `Knight.dll` 和 `KIS.dll`。

在本地准备 `GG_Sly` 素材目录，包括 `07_原图与数据/GG_Sly.json`、清单对应图像、`04_共用特效` 和 `05_声音`。游戏素材、第三方程序集、成品 DLL 和个人记录均不随源码分发。仓库包含制作动作所用的脚本和自绘的暗影尾迹。

在仓库根目录打开 PowerShell，将下方两个路径换成本机目录。

```powershell
$env:SILKSONG_GAME = 'D:\Games\Hollow Knight Silksong'
$env:SLY_ASSETS = 'D:\Assets\GG_Sly'
npm.cmd ci --prefix rig
node rig/guard.js
node rig/render.js
python mod/build.py
```

构建产物为 `mod/build/SlyPlayer.dll`。将它复制到 `BepInEx/plugins/SlyPlayer/` 即可。构建脚本不会启动游戏或自动覆盖插件。只修改 C# 时可以复用本地图集，直接运行 `python mod/build.py`。

### 验证

```powershell
python mod/test.py
python test_settings.py --gui
python analysis/test_analyze.py
```

战斗逻辑及其测试在 [mod](mod)，动作生成与预览在 [rig](rig)，日志分析工具在 [analysis](analysis)。

</details>
