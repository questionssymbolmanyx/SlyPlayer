# Sly Player · 可操作斯莱

《空洞骑士：丝之歌》角色模组 · Windows · v1.0.0

在纺络用斯莱的巨型骨钉战斗。地面连砍两刀，第三刀带着斯莱腾空旋转。你可以等他自然落下，也可以在空中接一记下刺，落地时横扫身前的敌人。

切换到**狂暴**后，按住攻击键就能沿指定方向飞行。贴上墙壁或天花板，换个方向蹬出，冲到敌人身边再用三段电锯斩收招。

## 安装与切换

1. 准备好 Windows 版《空洞骑士：丝之歌》、BepInEx 5 和 KnightInSilkSong 0.6.7。先确认小骑士能正常切换。
2. 退出游戏。将**安装包**里的 `BepInEx` 文件夹合并到游戏根目录。安装完成后应有 `BepInEx/plugins/SlyPlayer/SlyPlayer.dll`。如果下载的是仓库源码，请先按下方步骤构建。
3. 进入存档，等角色可以自由行动时按 **F6** 切换为斯莱。再按 F6 回到小骑士，按 F5 回到大黄蜂。

## 第一套连招

**J → J → J → 空中旋转时按 S＋I**

在上方开阔的平地上，先松开方向键，分三次轻点 J。第三刀自动起跳，看到骨钉转起来就按 S＋I。等旋转结束，斯莱会向下刺出第四刀。整套连招零蓝可用。等到收刀后再按就接不上了。

## 常用招式

下表用 J 表示攻击键，W 和 S 表示上、下方向。改过按键时，以游戏里的攻击和移动绑定为准。I 为键盘 I 键。

| 操作 | 效果 |
| --- | --- |
| 空中轻点 J | 正反手交替挥斩，出刀时稍缓下落，可左右移动 |
| W＋J / 空中 S＋J | 原地过顶斩 / 脚下弧形斩，向下命中会弹起 |
| 蓄满 J 松开 | 大斩。冲刺中松开可打出冲刺斩 |
| 蓄满 J，按住 W 松开 J | 旋风斩。保持 W 上升，旋转中再点两次 J 可分段延长到 1.25 秒 |
| I | 架刀弹反。听到「叮」表示开始架刀，成功后自动转身追击 |
| W＋I | 在当前位置发动三段电锯斩，期间可缓慢移动 |
| S＋I | 地面起跳下砸，空中直接下刺 |
| T | 地面后撤 |
| F7 | 切换常态与狂暴。狂暴时按住 J 飞行，用方向键控制路线 |

I 系技能按法术费用扣蓝，默认每次 33，装备法术扭曲者时为 24。**只有平砍第三刀接第四刀免费。** 主动电锯接下坠会分别扣费，弹反成功后的自动反击不另收费。I 系命中不回蓝。

[完整操作与伤害表](docs/guide.txt) · [神居招式对照](docs/mapping.txt) · [手感参数](docs/斯莱手感参数表.txt) · [实战记录与复盘](docs/debug.txt)

## 手感设置和记录

退出游戏后可运行 [settings.pyw](settings.pyw) 调整连段时间、飞行速度和记录选项。游戏内按 F8 标记不顺手的时刻，F9 查看面板，F10 开关记录。日志默认保存在本机的 `%LOCALAPPDATA%\SilksongProfiles\SlyCombat`。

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
