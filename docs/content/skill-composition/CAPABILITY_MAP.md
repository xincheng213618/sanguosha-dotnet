# 技能能力地图

先按 [机制契约](contracts/README.md) 定位规则归属，再沿下表查看生产入口及当前消费者。规则配置与表达式见 [运行时规范](RUNTIME.md) 和 [表达式](RUNTIME_EXPRESSIONS.md)。

## 补齐一个概念的步骤

1. 从本次涉及的技能和调用方确认规则的对象、时机、费用及其返回值。使用同一规则含义却需要新增专属指令、多个判断点或人物间调用时，检查现有公共入口是否缺失。
2. 由拥有该规则的模块提供共享操作或查询。简单技能用 JSON 步骤和表达式组合，复杂技能用类型化 C# 调用共享能力。技能的发动条件、分支和后果保存在同一实现。
3. 迁移本次涉及的消费者并移除失去用途的转发。规则归属、边界或语义变化写入 [对应契约](contracts/README.md)，验证入口见 [开发门禁](../../DEVELOPMENT_GATES.md#verification-workflow)。

## 当前入口与示例

| 规则 | 生产入口 | 当前消费者 |
| --- | --- | --- |
| 从指定公开牌堆重铸 | [选材和来源验证](../../../src/Characters/su-yue/mobile/Runtime/SuYueRules.cs)、[成组重铸](../../../src/CardGame.Core/ProgramBoundCardsRecast.cs)、[结算契约](contracts/MATERIALS_AND_MOVEMENT.md) | [苏越](../../../src/Characters/su-yue/mobile/Runtime/Zhudian.cs) |
| 按本阶段实际用牌数选花色与追加次数 | [选花色](../../../src/CardGame.Core/ProgramPlaySuitChoice.cs)、[阶段次数](../../../src/CardGame.Core/ProgramPhaseUseBonus.cs)、[配置](RUNTIME_CARD_ACTIONS.md#选择本阶段用牌花色) | [邴原](../../../src/Characters/bing-yuan/mobile/Skills/mobile-bing-yuan.rules.json) |
| 猜用牌后同类手牌数与双向出杀 | [猜数和连续次数](../../../src/CardGame.Core/ProgramHandCountPrediction.cs)、[指定用牌人出杀](../../../src/CardGame.Core/Runtime/Rules/CommittedUseVirtualSlashes.cs)、[配置](RUNTIME_CARD_ACTIONS.md#猜同类手牌数) | [费曜](../../../src/Characters/fei-yao/card/Skills/card-fei-yao.rules.json) |
| 回合开始发标与按来源结算摸牌 | [回合开始](contracts/SKILLS_AND_STATES.md#actual-turn-start)、[标记结算](../../../src/CardGame.Core/Runtime/Rules/IssuedMarkerDrawRuntime.cs) | [董绾](../../../src/Characters/dong-wan/card/Skills/card-dong-wan.rules.json) |
| 按花色限制转化次数与逐目标查伤害 | [配置](RUNTIME_CARD_ACTIONS.md#按花色限制转化次数)、[用牌记录](../../../src/CardGame.Core/EngineOwners/CoreGameEnginePlayCardHistoryRuntime.PlayCardHistory.cs)、[逐目标结算](contracts/USE_RESOLUTION.md#native-execution-and-typed-returns) | [董绾](../../../src/Characters/dong-wan/card/Skills/card-dong-wan.rules.json) |
| 废除装备栏并使用同副类别牌堆装备 | [废栏付款](../../../src/CardGame.Core/Runtime/Rules/EquipmentSlotPayment.cs)、[装备检索和使用](../../../src/CardGame.Core/EngineOwners/CoreGameEngineDeckEquipmentProgramsRuntime.DeckEquipmentPrograms.cs)、[配置](RUNTIME_MOVEMENT_AND_ZONES.md#废除装备栏与使用牌堆装备) | [曹安民](../../../src/Characters/cao-an-min/card/Skills/card-cao-an-min.rules.json) |
| 复用同包的主动技、状态和触发配置 | [同包技能复用](RUNTIME.md#同包技能复用)、[加载校验](../../../src/CardGame.Core/SkillPrograms.cs) | [界曹植](../../../src/Characters/cao-zhi/classic/Skills/classic-cao-zhi.rules.json)、[势陈到](../../../src/Characters/chen-dao/card-overseas-shi/Skills/card-overseas-shi-chen-dao.rules.json)、[势于吉](../../../src/Characters/yu-ji/mobile-overseas-shi/Skills/card-overseas-shi-yu-ji.rules.json) |
| 持续到本人回合结束的出杀次数 | [用牌次数与有效期](contracts/USE_LEGALITY.md#quotas-directed-rights-and-attack-range)、[回合效果存储](../../../src/CardGame.Core/CardUseModules.cs) | [一将成名界曹植](../../../src/Characters/cao-zhi/card-anniversary-jie/Runtime/AnniversaryJieJiushi.cs) |
| 扣置后私选装备 | [扣置与归还](../../../src/CardGame.Core/EngineOwners/CoreGameEngineProgramHoldCardsRuntime.ProgramHoldCards.cs)、[单选与子集](../../../src/CardGame.Core/CardSubsetSelector.cs)、[私有视图](../../../src/CardGame.Core/EngineOwners/CoreGameEngineCardSubsetViewsRuntime.CardSubsetViews.cs) | [一将成名界徐盛](../../../src/Characters/xu-sheng/card-anniversary-jie/Skills/card-anniversary-jie-xu-sheng.rules.json) |
| 指定唯一目标后随机改目标 | [合法目标](../../../src/CardGame.Core/Runtime/Rules/SoleTargetAlternatives.cs)、[原牌改目标](../../../src/CardGame.Core/Runtime/Rules/SoleTargetAssignment.cs)、[原牌续接](contracts/USE_RESOLUTION.md#sole-target-assignment) | [卞喜](../sources/card-bian-xi.md) |
| 交牌或追加目标并限制响应 | [同类别异牌名求援](../../../src/CardGame.Core/EngineOwners/CoreGameEngineSameTypeActualUseAidRuntime.SameTypeActualUseAid.cs)、[虚拟杀目标续接](contracts/USE_RESOLUTION.md) | [一将成名界伏皇后](../../../src/Characters/fu-huang-hou/card-anniversary-jie/Skills/card-anniversary-jie-fu-huang-hou.rules.json) |
| 上一次实际用牌 | [实际用牌历史](../../../src/CardGame.Core/Session/ProgramEventHistoryIndex.CardUseFacts.cs)、[声明顺序与牌面](contracts/USE_RESOLUTION.md#actual-use-and-phase-history) | [郤正](../sources/card-xi-zheng.md) 比较共同目标，[一将成名界沮授](../sources/card-anniversary-jie-ju-shou.md) 比较花色和点数。 |
| 实体与移动 | [AtomicCardMovementRuntime](../../../src/CardGame.Core/Runtime/Rules/AtomicCardMovementRuntime.cs)、[实际弃牌阶段查询](../../../src/CardGame.Core/Runtime/Rules/ActualDiscardRecoveryPhaseRuntime.cs) | [移动界固政](../../../src/Characters/zhang-zhao-zhang-hong/boundary-mobile/Runtime/CharacterZhangZhaoZhangHongBoundaryMobileRuntime.BoundaryZhangZhaoMobile.cs) 从原阶段取弃牌，并在归还子流程后确认余牌仍可领取。 |
| 持续牌区 | [精确选牌后移动](../../../src/CardGame.Core/ProgramCardActionOperationDefinitions.cs)、[随机绑定区内实体](../../../src/CardGame.Core/Runtime/Rules/BindRandomOwnedZoneCards.cs) | 界钟会【权计】由实际回合角色选牌置入「权」。【排异】在原发动帧抽取样本，由实际移动提交费用。 [Card 界钟会](../sources/card-jie-zhong-hui.md) |
| 移动后的追加结算 | [移动窗口](../../../src/CardGame.Core/Runtime/Rules/CardsMovedWindowRuntime.cs)、[移动契约](contracts/MATERIALS_AND_MOVEMENT.md#acquisition-give-and-exact-movement-requests) | [界马忠](../sources/card-jie-ma-zhong.md) 记录赠牌首次实体离手，随原移动窗口结算摸牌。 |
| 数值与限额 | [MatchTurnNumericQueries](../../../src/CardGame.Core/Runtime/Rules/MatchTurnNumericQueries.cs)、[MatchHandLimitQueries](../../../src/CardGame.Core/Runtime/Rules/MatchHandLimitQueries.cs) | [界英姿](../../../src/Characters/zhou-yu/boundary/Skills/boundary-zhou-yu.rules.json) 声明摸牌修正。 |
| 技能触发与续接 | [ProgramTriggerRuntime](../../../src/CardGame.Core/Runtime/Rules/ProgramTriggerRuntime.cs)、[SkillProgramExecutor](../../../src/CardGame.Core/SkillProgramExecutor.cs) | [经典苦肉](../../../src/Characters/huang-gai/classic/Skills/classic-kujin-skills.rules.json) 在同一规则中串接失去体力和摸牌。 |
| 限定触发恢复 | [用牌与弃牌点数匹配](../../../src/CardGame.Core/ProgramCardActionOperationDefinitions.cs)、[触发次数规则](../../../src/CardGame.Core/Runtime/Rules/ProgramTriggerUsageRuntime.cs) | [一将成名界关平](../sources/card-anniversary-jie-guan-ping.md) 按原用杀点数和实际弃牌恢复竭忠。 |
| 用牌、响应与转化 | [原生目标准入](../../../src/CardGame.Core/EngineOwners/CoreNativeTargetLegalityRuntime.Main.cs)、[原生用杀](../../../src/CardGame.Core/EngineOwners/CoreNativeSlashUseRuntime.Main.cs) | [经典武圣](../../../src/Characters/guan-yu/classic/Skills/classic-wusheng-skills.rules.json) 声明红色实体当杀，可主动使用也可响应。 |
| 摸牌后标记本次入手的牌 | [手牌标记](contracts/SKILLS_AND_STATES.md#physical-marks-and-hand-limits)、[区域移动](../../../src/CardGame.Core/CardZones.cs) | [OL 王皑](../sources/ol-wang-ai.md) 仅标记实际摸到的牌，离手即清除，手牌公开时仍隐藏私人标记。 |
| 按座次追杀与次数返还 | [原用牌与子杀](../../../src/CardGame.Core/Runtime/Rules/CommittedUseVirtualSlashes.cs)、[目标限制](contracts/USE_LEGALITY.md) | [移动版彻里吉](../sources/mobile-che-li-ji.md) 以每次实际用牌计算弃牌数，返还次数保留用牌记录。 |
| 虚拟牌结算 | [原生虚拟决斗](../../../src/CardGame.Core/Runtime/Rules/NativeProgramDuelUses.cs)、[程序虚拟杀](../../../src/CardGame.Core/EngineOwners/CoreGameEngineProgramTurnPhaseRuntime.ProgramTurnPhase.cs) | [海外势太史慈](../sources/card-overseas-shi-tai-shi-ci.md) 的【酣战】和【战烈】在各自的原生用牌结束后返回技能。 |
| 伤害与用牌资格 | [实际回合伤害记录](../../../src/CardGame.Core/Runtime/Rules/ActualTurnDamageRecipientsRuntime.cs)、[原生牌名准入](../../../src/CardGame.Core/ProgramCardLegality.cs) | [势颜良](../sources/card-shi-yan-liang.md) 的次数豁免和强制手牌牌名读取同一份受伤记录。[界曹叡](../sources/card-anniversary-jie-cao-rui.md) 按回合拥有者首次造成伤害的原始伤害帧提供额外发动机会。 |
| 待结算伤害与换技 | [伤害调整与体力支付](../../../src/CardGame.Core/ProgramDamageAdjustment.cs)、[换技](../../../src/CardGame.Core/Runtime/Rules/ProgramSkillChangeRuntime.cs) | [界张春华](../sources/card-anniversary-jie-zhang-chun-hua.md) 用同一窗口的伤害值支付体力并增加伤害，改写后的技能从下一段伤害起生效。 |
| 当轮花色禁用 | [轮首选择](../../../src/CardGame.Core/RoundSuitUseProhibitions.cs)、[已施加用牌限制](../../../src/CardGame.Core/Runtime/Rules/AppliedCardActionRestrictionsRuntime.cs) | [擎北](../../../src/Characters/chen-shi/card/Skills/card-chen-shi.rules.json) 从同一条限制读取禁用花色及摸牌数。 |
| 判定与伤害返回 | [原生判定](../../../src/CardGame.Core/EngineOwners/CoreNativeJudgmentRuntime.Main.cs)、[原生伤害落定](../../../src/CardGame.Core/EngineOwners/CoreNativeDamageApplicationRuntime.Main.cs) | [OL 煞决](../../../src/Characters/xu-rong/ol/Runtime/CharacterXuRongOlRuntime.XuRongObservers.cs) 从本次濒死的原伤害读取来源和候选实体。[OL 掠命](../../../src/Characters/zhang-ji/ol/Runtime/CharacterZhangJiOlRuntime.LuemingPrograms.cs) 对照所选点数与原判定的最终结果。 |
| 首次实际进入濒死 | [濒死入口事实](../../../src/CardGame.Core/Runtime/Rules/DyingEntryFactsRuntime.cs)、[死亡与返场](contracts/DEATH_AND_RETURN.md) | [界诸葛诞](../sources/card-jie-zhuge-dan.md) 按其他角色本局每人的首次濒死加上限和回复。 |
| 阶段入口 | [弃牌阶段入口](../../../src/CardGame.Core/EngineOwners/CoreActualDiscardPhaseRuntime.Main.cs)、[摸牌起始候选](../../../src/CardGame.Core/Runtime/Rules/ProgramDrawDiscardWindowEntryRuntime.cs) | [移动克己](../../../src/Characters/lu-meng/mobile/Skills/mobile-lu-meng.rules.json) 声明进入弃牌阶段前的跳过选择。[界勇略](../sources/card-jie-han-hao-shi-huan.md) 在其他角色的实际阶段入口可以弃置其区域牌。 |
| 额外阶段 | [回合内阶段调度](../../../src/CardGame.Core/Runtime/Rules/ProgramPhaseSchedulingRuntime.cs)、[结束阶段返回契约](contracts/RUNTIME_BOUNDARIES.md) | [一将成名界精策](../sources/card-anniversary-jie-guo-huai.md) 在原结束阶段完成后，依次执行已获得的摸牌或出牌阶段。 |

早期迁移及分批消费者核对见 [历史能力地图](https://github.com/xincheng213618/sanguosha-dotnet/blob/77ab25557053b2e6c1033af6c6f392484c5b71dd/docs/content/skill-composition/CAPABILITY_MAP.md)。
