# 斯莱来纺络了

[下载 Sly Player 1.0.0](https://github.com/questionssymbolmanyx/SlyPlayer/releases/download/v1.0.0/SlyPlayer-1.0.0.zip) · [安装说明](#怎么装) · [出招表](docs/guide.txt)

起因是看到了[小骑士的模组](https://github.com/MCXGK3/KnightInSilkSong)。小骑士都能来《丝之歌》了，那能不能把斯莱也弄过来？

打神居的时候，斯莱前两刀都躲过去了。心想，这下总够远了吧？然后就看着一整只斯莱连人带刀转到脸上。

现在轮到你转了。

## 进游戏先试这两招

**找个天花板高点的地方，连点三下 J。** 第三刀会自己起跳。想往下砸，就趁还在转的时候按一下 **S＋I**，落地再扫一刀。这套空蓝也能打。

这里有个小插曲。最早第三刀转完再点 J 就能下砸，结果实战时，明明只是想在空中补一刀，一按就栽下去了。后来干脆把下砸单独交给了 S＋I。现在转完想飘到哪儿落地，自己按左右就行。

**再按 F7，按住 J 往墙上飞。** 贴住右墙，给个左下试试。斯莱会蹬出去，飞到敌人跟前自己刹车、开转。这就是神居二阶段的那只电锯。玩够了再按一次 F7 切回常态。

## 怎么装

Windows 版。**如果你按 F5 已经能切出小骑士，直接从第 2 步开始。**

1. 先装小骑士。我这边用的是 [KnightInSilkSong 0.6.7](https://thunderstore.io/c/hollow-knight-silksong/p/shownyoung/KnightInSilksong/v/0.6.7/)，记得把它的[三个前置](https://thunderstore.io/c/hollow-knight-silksong/p/shownyoung/KnightInSilksong/v/0.6.7/required)一起装上（BepInExPack Silksong、I18N、SilksongPrepatcher）。进存档试一下 F5，能在大黄蜂和小骑士之间切换就行。
2. 退出游戏，到 [Releases](https://github.com/questionssymbolmanyx/SlyPlayer/releases/tag/v1.0.0) 下载 **`SlyPlayer-1.0.0.zip`**。GitHub 附带的两份 `Source code` 是源码，里面没有编译好的插件。
3. 解压后，把包里的 `BepInEx` 文件夹合并到你装小骑士的地方。手动安装和模组管理器的目录不一样，见下表。
4. 进存档，等角色站稳，松开攻击键，按 **F6**。手里多了一把比自己大好几倍的骨钉，就装对了。

| 你平时怎么启动游戏 | `BepInEx` 放哪儿 |
| --- | --- |
| 直接从 Steam 启动，手动装的模组 | 右键游戏 → 管理 → 浏览本地文件。放到和 `Hollow Knight Silksong.exe` 同一级 |
| 从 r2modman 启动 | 选中装有小骑士的配置，在 Settings → All → Browse profile folder 打开的目录里合并。装完从同一个配置启动 |

如果 F5 能用、F6 没反应，先找找 `BepInEx/plugins/SlyPlayer/SlyPlayer.dll`。中间多套了一层 `BepInEx` 或压缩包同名文件夹，就把 `SlyPlayer` 整个文件夹移到 `plugins` 下。压缩包里的说明、设置工具和分析脚本可以另放，单纯玩游戏不用装 Python。

## 剩下的按键

这里用 J 表示攻击，W、S 表示上、下。改过键的话按自己的来，I 用键盘上的字母 I。

| 想做什么 | 怎么按 |
| --- | --- |
| 换角色 | F6 切斯莱，再按一次回小骑士。F5 回大黄蜂 |
| 上劈、下劈 | W＋J 过顶扫。空中 S＋J 往脚下扫，打中会弹起来 |
| 大斩、冲刺斩 | 常态下按住 J 蓄满，松开出大斩，冲刺途中松开出冲刺斩 |
| 旋风斩 | 蓄满后按住 W 松开 J。继续按 W 能往上飞，转的时候再点两下 J 能延长到 1.25 秒 |
| 弹反 | 快挨打时按 I。听到「叮」是架好了，接到招才会自动追过去反砍一刀 |
| 电锯斩 | W＋I 连转三段，可以慢慢挪位置 |
| 下砸 | S＋I，地面先跳再砸，空中直接往下。第二刀接这招会起跳，第三刀接这招免费 |
| 后撤 | 站在地上按 T |

I 系招式默认一次用 33 蓝，戴法术扭曲者用 24 蓝，命中不回蓝。**W＋I 的电锯接下砸要花两份蓝，平砍第三刀接下砸一份都不用。** 两个动作看着很像，别按混了。

## 哪一刀不对劲？

遇到按了没出招、莫名其妙转了个身之类的情况，当场按一下 **F8**，游戏会在日志里留个标记。反馈时带上房间名、按键顺序和标记编号，就能顺着那几秒查到是哪一刀没接上。

日志默认保存在本机的 `%LOCALAPPDATA%\SilksongProfiles\SlyCombat`。按 F9 看面板，F10 开关记录。想自己调手感，退出游戏后打开压缩包里的「斯莱记录设置.pyw」。

[完整操作与伤害表](docs/guide.txt) · [神居招式对照](docs/mapping.txt) · [手感参数](docs/斯莱手感参数表.txt) · [实战记录与复盘](docs/debug.txt)

感谢 [MCXGK3 的 KnightInSilkSong](https://github.com/MCXGK3/KnightInSilkSong)。斯莱的角色切换和不少基础动作都靠它。原作及角色归 Team Cherry 所有。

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
