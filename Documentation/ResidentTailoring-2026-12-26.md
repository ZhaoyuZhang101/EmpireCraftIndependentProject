# 居民衣装与各地住居

适用分支为 `Didu_main`。居民的身份、职业、寻路、时钟、住所和建筑台账仍由现有模拟维护。美术生成器只消费这些值，不向存档添加服饰和室内字段。

## 居民

- `ResidentPattern.cs` 在原动作图集的绑定姿态下缝合裤腿、裆部、躯干、两侧袖窿、手掌和颈部。每一圈共用边界顶点，面积加权法线避免关节处明暗突变。鞋、头部、帽饰和装备有各自的封口。没有按四肢和衣服叠球的旧身体。
- `ResidentPattern.Portrait.cs` 用头部横截面、顺着脸型的局部起伏和发际线构建眉弓、鼻、下颌、耳与发式。近景保留较密的鼻部和头发轮廓。远景使用两套简化版身体，仍由相同动作驱动。
- `HanTownPose.cginc` 读取主骨、次骨和权重。第二骨编码在 `fabric.w`，整数高位为骨骼索引，低八位为混合权重。衣摆随跨步和坐姿变化。人物主体、描边、选取与阴影应使用相同形变。
- `HanTownVillager.Tailoring.cs` 和 `HanTailoring.cginc` 共享实例参数。外观种子选取五组裁型与四种细节。姿势、负重、轮班、镜头远近和室内外不会重抽种子。职业、气候遮盖和时代仍可按规则改变穿戴方式。
- `_HanLook.z` 的低八位保留染色索引，后十六位依次为五位款号、三位时代、四位职业以及性别、遮盖、外衣、坐姿标志。零款号为兼容值。上限为精确可表示的 24 位无符号整数。`_HanLook.y` 的百位选工装，十位和个位仍索引近现代配色和胡须。
- 城防和跨时代兵种使用新的基础人体，保留原军械、护甲、坐骑和装备插槽。服役时清除常服选择，返回平民状态时恢复。城外作业、商铺顾客与室内职工也使用这套身份和衣着规则。

- `RtsUnitPortraitStage` 为两种长枪调整了展示角度。时代兵种按高度取全身，背景的金边和徽章位于取景框上方。测试通过独立渲染背景，检查人物上方的金色像素。

## 房屋与内饰

`TownArchitecture.CultureStyle` 是 29 种建筑风格的统一索引，包含通用风格和冬营。枚举顺序同时用于图集和着色器。别名统一交给 `StyleOf`。新增风格时同步检查屋顶、五位风格索引、室内木作和人物头饰。

| 层次 | 主要入口 | 稳定性与约束 |
| --- | --- | --- |
| 街道 | `CityStreetHouses`、`CityViewStage`、`LivingCitySurface.Lots` | 原有六种门位与用途继续决定动线。地址选择同一平面的外立面、屋脊、窗型和附属构件。远近模型共享选择依据。 |
| 早期建筑与庭院 | `CityTribalModels`、`TownArchitecture.Homesteads` | 营舍、长屋、堂屋与附屋在原始地块内变化。保留圆形、多边形、台基和庭院的独立剖切逻辑。 |
| 多层建筑 | `CityLandmarkSpec`、`CityLandmarkGeometry.Regional` | 风格参与缓存键，低细节模型保留翼楼、退台和天井轮廓。 |
| 民居陈设 | `ResidentialStyle`、`ResidentialPlan`、`CityInteriorArt` | 每层按地址偏移七款。四种分区组合搭配五套家具。偏门不镜像入口，圆屋按墙边界限制家具。 |
| 其他用途 | `CityInteriorArt.Workplaces`、`CityInteriorArt.Fixtures`、`CityInteriorLandmarks`、`TownArchitecture.AudienceHall` | 桌椅、货架、设备和礼仪空间按用途布置。工位、入口、动作插槽与通道保留。殿堂按需构建并在关闭后回收。 |
| 活动 | `LivingCitySurface.Interiors`、`InteriorLife`、`InteriorActors` | 人物、床铺、蒸汽、灯光和路线共用房间变换。默认保留完整屋顶。 |

邻镇共享基础住宅时核对建筑风格与时代。城墙地域相同并不意味着屋顶和窗格相同。手动切换建筑风格会清除邻镇的旧缓存。圆屋剖面用实际弧墙、墙柱、下层与中心偏移约束占地，超界时等比收窄，并把收窄后的尺度交给室内寻路。

住宅图版覆盖每种风格的 25 个系列与时期组合，每组展示 20 款。民居内饰覆盖六阶段，另外 32 种用途按各自的代表时期取样。变体由网格和参数生成。图版中每一格独立取景，尺寸以街景为准。

首次进入街区时，高层后台任务与普通住宅共用每帧一次的预热上传额度。优先消费已完成的任务，普通地块按镜头中心向外扫描。第一块地面上传用时超过 5 毫秒时继续保留完整区域图一帧，下一帧再进入淡入。已经挂接的街景不走此延后路径。

## 复测

只把 `Validation/Rendering/LivingCityPlayProbe*.cs` 编入隔离测试玩家。使用 `ORBIS_CITY_PLAYER_TEST`，Windows D3D11、1600×900、`-earthWidth 256`。下表中每个可选参数单独运行，给每次运行指定独立的 `-cityReport` 目录。

| `-cityMode` | 参数与检查 |
| --- | --- |
| `ResidentVariants` | 默认检查闭合边、法线、骨骼、三角面数和衣装编码。另行运行 `-fittings 1`、`-portraits 1`、`-lookbook 1`、`-turntable 1`、`-motionFilm 1`。 |
| `ArchitectureVariants` | 默认检查 78 组几何。分别用 `-cultures 1`、`-regionalTowers 1`、`-homesteads 1`、`-interiorDesigns 1`、`-tradeDesigns 1`、`-venueDesigns 1` 测试不同生成路径。`-cultures`、`-regionalTowers`、`-interiorDesigns` 拍完整地区图版时追加 `-fullCatalog 1`。 |
| `EraRooms` | 验证剖切开关、侧门、上层、生活时序与台基。`-walkStyles 1` 通过测试城的建筑风格和阶段预览逐户拍摄，可用 `-skipStyles`、`-styleCount` 分段。关闭测试时恢复手动风格与预览开关。`-districtStyles 1` 单独验证相邻街区风格复用与隔离。 |
| `DayBench`、`TraceDrive` | 对比冷进城、往返、滚轮和站稳后的帧时间。基准临时解除 60 帧限制，不能只用平均 FPS 描述进城体验。 |
| `CityYears` | `-seat 18 -years 1000 -film 1` 跟拍洛美。另设 `ORBIS_QA_SLOT` 指向独立存档副本，配合 `-resumeMonth`、`-years`、`-requireAutosave 1` 验证长局恢复。测试存档与用户存档隔离。 |

`Validation/EmpireCraft` 包含 `AccessionSeat`、`LongCampaignSave`、`FullSave` 和 `CityLeaderReload`。原生 shader 门禁运行 `python Validation/Rendering/verify_d3d_shaders.py`。

## 本轮结果

- 29 种风格 × 6 阶段，实机进入 174 户，拍摄完整屋顶、清晨和晚间 522 张。斯瓦希里九边形住宅从超界约 16 厘米修到全屋落入地块。256 组同城墙区域、不同建筑风格的相邻样本全部隔离，58 组相同风格继续复用。
- 580 组网格，近景最多 5,180 个三角面，远景 1,096 个。232 组城防、252 组时代装备、70 次退役复原和 21 张时代兵种肖像通过。1,152 个动作关键姿势，576 个握点的最大误差 2.9 毫米，240 条室内 A* 往返。全工程 372 个原生 D3D11 变体通过。
- RTX 5070 Laptop，Ultra，1600×900，固定 768 帧平均 165.37 FPS，P95 8.58 毫秒。连续滚轮与拖动 1,000 帧平均 140.00 FPS，P95 12.54 毫秒，15 帧超过 16.67 毫秒。另计的首次进入现代城最长帧 117.91 毫秒。首次进城与平稳游玩应分别判断。

## 边界与回退

- 衣装编码唯一不代表有 3,840 个手工模型。图版几何比较、动作抽样和室内 A* 往返不能保证所有动画组合均不穿模。
- 千年模拟按真实世界步长推进，每月等待系统结算。确认原城仍在并按已发布的施工布局计数。255 个取景点只检查该城已登记建筑的足迹和路面重叠，未穷举每座城的入口和路口。
- 手动切换的六个规划阶段与自然模拟分开记录。本局未到现代。没有修改科技价格、国库、人口或资源平衡。
- 若只回退美术，整体回退居民和住宅的源代码及其测试。混用新网格与旧版顶点解码会使动作失效。长局存档与空缺王位修复单列提交，回退美术时可保留。大档一旦超过旧版解压上限，不应再用旧版读取。
