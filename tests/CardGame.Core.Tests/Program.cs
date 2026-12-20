using System.Text.Json;
using System.Reflection;
using CardGame.Content.Standard;
using CardGame.Core;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);

if (args.Contains("--filter", StringComparer.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Use --filter=<name>; an incomplete filter must not start the full suite.");
    return 2;
}

if (ProgramToolCommands.TryRun(args, out var programToolExitCode))
    return programToolExitCode;

if (args.FirstOrDefault() == "--ai-inspect")
{
    TacticalAiSimulation.Inspect(int.Parse(args[1]), int.Parse(args[2]), args[3]);
    return 0;
}

if (args.FirstOrDefault() == "--ai-batch")
{
    TacticalAiSimulation.Run(args[1]);
    return 0;
}

if (args.FirstOrDefault() == "--ai-duel")
{
    if (args.Length is < 2 or > 8 || args.Skip(2).Take(4).Any(value => !int.TryParse(value, out _)))
    {
        Console.Error.WriteLine("Usage: --ai-duel <output.json> [pairs] [baseline-policy] [candidate-policy] [first-pair] [mixed|wushuang-smoke|wushuang] [wushuang-pool-snapshot.json]");
        return 2;
    }
    try
    {
        return TacticalAiDuelEvaluation.Run(args[1],
            args.Length > 2 ? int.Parse(args[2]) : 12,
            args.Length > 3 ? int.Parse(args[3]) : args.Length > 6 && args[6].StartsWith("wushuang", StringComparison.OrdinalIgnoreCase)
                ? AiDecisionPolicy.RebelCoordinationVersion : AiDecisionPolicy.CooperativeCategoryGiftVersion,
            args.Length > 4 ? int.Parse(args[4]) : null,
            args.Length > 5 ? int.Parse(args[5]) : 0,
            args.Length > 6 ? args[6] : "mixed", args.Length > 7 ? args[7] : null);
    }
    catch (ArgumentException exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 2;
    }
}

if (args.FirstOrDefault() == "--ai-identity")
{
    if (args.Length is < 2 or > 9 || args.Skip(2).Take(4).Any(value => !int.TryParse(value, out _)) ||
        args.Length > 7 && !args[7].Equals("all", StringComparison.OrdinalIgnoreCase) && !int.TryParse(args[7], out _))
    {
        Console.Error.WriteLine("Usage: --ai-identity <output.json> [seeds] [baseline-policy] [candidate-policy] [first-seed] [standard|active|classic] [5|8|all] [all|control|LordAndLoyalists|Rebels|Renegade]");
        return 2;
    }
    try
    {
        return IdentityAiEvaluation.Run(args[1],
            args.Length > 2 ? int.Parse(args[2]) : 12,
            args.Length > 3 ? int.Parse(args[3]) : AiDecisionPolicy.TacticalPlanningVersion,
            args.Length > 4 ? int.Parse(args[4]) : null,
            args.Length > 5 ? int.Parse(args[5]) : 0,
            args.Length > 6 ? args[6] : "standard",
            args.Length > 7 && !args[7].Equals("all", StringComparison.OrdinalIgnoreCase) ? int.Parse(args[7]) : null,
            args.Length > 8 ? args[8] : null);
    }
    catch (ArgumentException exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 2;
    }
}

var unknownArguments = args.Where(argument =>
    !argument.StartsWith("--filter=", StringComparison.OrdinalIgnoreCase) &&
    !argument.Equals("--verbose", StringComparison.OrdinalIgnoreCase)).ToArray();
if (unknownArguments.Length > 0)
{
    Console.Error.WriteLine("Unknown Core check argument; use one or more --filter=<name> and optional --verbose.");
    return 2;
}

// Existing card-effect fixtures retain automatic discards to isolate their scenarios.
// Default/manual discard validation and complete-match coverage live in ManualDiscardChecks.
var tests = new (string Name, Action Body)[]
{
    ("Death interactions: self Fire Attack chain removes a dead source and preserves only the qualified Xianfu echo cold", DeathInteractionChecks.FireAttackChainLosesDeadSourceAndPreservesOnlyQualifiedXianfuCold),
    ("OL Xi Zhi Cai Chouce: exhausted judgment returns original damage and Slash cold", OlXiZhiCaiChouceJudgmentChecks.ExhaustedJudgmentReturnsOriginalDamageAndSlashCold),
    ("Classic Cao Rui Huituo: empty native judgment returns the original Slash cold", ClassicCaoRuiHuituoJudgmentChecks.EmptyJudgmentHasNoBenefitAndReturnsOriginalSlashCold),
    ("Anniversary Zhang Huan Yiju: only the current sole Duel target pays cold", AnniversaryZhangHuanYijuTargetChecks.YijuTaxesOnlyTheCurrentSoleDuelTargetCold),
    ("OL Yan Jun Guanchao: rankless actual use breaks the original Play pattern cold", OlYanJunGuanchaoRankChecks.RanklessUseBreaksOriginalPlayPatternCold),
    ("OL Cao Song Yizheng: paid first support does not charge second donor for dead target cold", OlCaoSongYizhengTargetDeathChecks.FirstPaidSupportReturnsWithoutChargingForDeadTargetCold),
    ("OL Zhang Yi Kangrui: paid draw does not offer recovery to the dead recipient cold", OlZhangYiKangruiRecipientDeathChecks.PaidDrawDoesNotOfferRecoveryToTheDeadRecipientCold),
    ("OL Tang Ji Jielie: paid health loss keeps original suit gift after suppression cold", OlTangJiJieliePaidGiftChecks.PaidHealthLossKeepsOriginalSuitGiftAfterSuppressionCold),
    ("OL Yang Wan Zhuihuan: first discard children return before second source damage cold", OlYangWanZhuihuanOrderChecks.FirstDiscardChildrenReturnBeforeSecondSourceDamageCold),
    ("mobile pursuit and gold state", MobilePursuitChecks.Run),
    ("Mobile Shi Chang Shi: private opening and all five pair appearances replay", MobileShiChangShiChecks.OpeningAndRestReturnPreserveAttendantReserve),
    ("Mobile Shi Chang Shi: credited rest resets Hengye and resumes the original Play cold", MobileShiChangShiChecks.CreditedRestDeathResetsHengyeAndReturnsToOriginalPlay),
    ("Mobile Shi Chang Shi Zimou: fourth actual use obtains a physical Slash family card cold", MobileShiChangShiZimouChecks.FourthActualUseObtainsPhysicalSlashFamilyCold),
    ("Mobile Yaozhuo: skips Shuangshu inserted Draw before natural Draw cold", MobileYaozhuoShuangshuChecks.WonYaozhuoSkipsInsertedDrawBeforeNaturalDrawCold),
    ("Applied response relations: actual names frozen uses and current counterspell nodes", AppliedResponseRelationChecks.ActualNamesFreezeNativeUsesAndCurrentCounterspellNodes),
    ("typed deferred capabilities preserve cycles ref out and match identity", DeferredCapabilityChecks.TypedFactoriesDeferCyclesAndRetainRefOutAndMatchIdentity),
    ("SP Pang Tong runtime: Guolun original paid exchange and gain child cold", CardGame.Core.Tests.SpPangTongRuntimeChecks.GuolunExchangeReturnsOriginalPaidChildrenCold),
    ("SP Pang Tong runtime: Songsang branches grant Zhanji without own draw recursion", CardGame.Core.Tests.SpPangTongRuntimeChecks.SongsangHealthBranchesGrantZhanjiAndExcludeItsOwnDraw),
    ("Ding Shang Wan runtime: Fengyan original paid draw and gift branches cold", DingShangWanRuntimeChecks.FengyanDamageBranchesKeepOriginalPaidDrawAndGiftCold),
    ("Qu Huang runtime: Qiejian paid draw field discard and round block cold", QuHuangRuntimeChecks.QiejianPaidDrawFieldDiscardAndRoundBlockCold),
    ("Qu Huang runtime: Nishou issued phase swap and native Lightning return cold", QuHuangRuntimeChecks.NishouIssuedPhaseSwapAndNativeLightningReturnCold),
    ("skill grant observations preserve payment baseline and consume changes once", CharacterSkillSetChecks.ObservationsPreservePaidBaselineAndConsumeChangesOnce),
    ("card movement pipeline preserves ordered providers and handled-empty indexes", CardMovementPipelineChecks.OrderedProvidersPreserveFirstMatchAndHandledEmptyIndexes),
    ("movement owner-zone loss qualifies before optional prompts", CardMovementProgramChecks.OwnerZoneLossQualificationPrecedesPrompts),
    ("Program stages: Yingjia actual return and both paid children cold", ProgramStageBehaviorChecks.YingjiaReturnsActualGainAndKeepsBothPaidChildrenCold),
    ("Program stages: original paid frame and refreshed receipt", ProgramStageRuntimeChecks.PaidReturnsKeepOriginalFrameAndExplicitPolicies),
    ("Program stages: termination order and declared transitions", ProgramStageRuntimeChecks.RecipesKeepTerminationOrderAndRejectInvalidTransitions),
    ("Program stages: malformed metadata and suspended callbacks", ProgramStageRuntimeChecks.MalformedMetadataAndSuspendingCallbacksCannotAdvancePaidStages),
    ("Seat acquisition: actual gains turnover and paid random children cold", CardGame.Core.Tests.SeatAcquisitionChecks.ActualGainsControlTurnoverAndColdRandomPayments),
    ("Seat acquisition: OL priority fallback and paid continuations cold", CardGame.Core.Tests.SeatAcquisitionChecks.PriorityRegionFallbackAndBothPaidContinuationsCold),
    ("Seat acquisition: retained gain settles once without false movement cold", CardGame.Core.Tests.SeatAcquisitionChecks.RetainedGainSettlesOnceWithoutFalseMovementAndRecoversCold),
    ("independent event history tracks pending replacement and committed identities", ProgramEventHistoryIndexChecks.IndependentIndexTracksPendingReplacementAndCommittedIdentities),
    ("independent command sessions isolate execution gates and recovery", CommandSessionChecks.IndependentSessionsIsolateExecutionAndRecovery),
    ("match runtime composition defers bindings and retries failed dependencies", ProgramRuntimeModuleChecks.MatchCompositionDefersBindingsAndRetriesFailedDependencies),
    ("Native card representation: original faces carriers and exact departures", NativeCardRepresentationChecks.OriginalFacesAndPhysicalDeparturesKeepOwningUseBoundaries),
    ("Native card-action invalidation: original use response nodes and simple boundaries", NativeCardActionInvalidationChecks.OriginalOwnersKeepUseResponseAndSimpleCancellationScopes),
    ("Hand-limit exemptions: shared declarations issued relations and lifetimes", HandLimitExemptionChecks.ContinuousAndIssuedRelationsShareOneCountingMatcher),
    ("Native Slash requests: original offer and paid acceptance", NativeProgramSlashRequestChecks.OriginalInstructionOwnsOfferSelectionAndPaidAcceptance),
    ("Native Slash requests: paid draw failure restores original owner cold", NativeProgramSlashRequestFailureChecks.PaidDrawChildCancelsOriginalRequestWithoutInventingUseCold),
    ("Hand limit exemptions: real recipient entry and partial discard cold", HandLimitExemptionIntegrationChecks.RealDeclarationsKeepRecipientAndEntryScopesThroughPartialDiscardCold),
    ("Native invalidation: paid ambush Dodge and independent later counterspell node cold", NativeCardActionInvalidationIntegrationChecks.RealAmbushPaymentsCancelDodgeAndOnlyTheirOwnCounterspellNodeCold),
    ("Native invalidation: real Chijie stops remaining chain damage and issued episodes cold", NativeCardActionInvalidationDamageChecks.RealChijieKeepsTheFirstHitAndStopsNativeChainDamageAndIssuedEpisodesCold),
    ("Native effect episodes: independent issuers empty queue immutable returns and cancellation", NativeCardEffectEpisodeChecks.OriginalUseQueuesIndependentSourcesAndConsumesEmptyEpisodesOnce),
    ("Native effect episodes: real Fengzi Zixi late targets source loss and cold", NativeCardEffectEpisodeIntegrationChecks.RealPaidWholeAndLocalEpisodesKeepLateTargetsAndIssuedSourceRightsCold),
    ("Native effect episodes: real Qiaodui gift delayed placement once and cold", NativeCardEffectEpisodePlacementChecks.RealQiaoduiGiftConsumesDelayedEpisodeWithoutPlacingTheEntityAgainCold),
    ("Native effect episodes: generic whole local Fangtian three targets and cold", NativeCardEffectEpisodeFangtianChecks.DeclaredWholeAndLocalEffectsKeepTheRealThreeTargetFangtianCursorCold),
    ("Native effect episodes: Fangtian dead original prefix and surviving late slot cold", NativeCardEffectEpisodeFangtianChecks.ExtraPassStartsBeyondTheDeadOriginalFangtianPrefixOnceCold),
    ("Native effect episodes: real Bingcai recast bound self rescue recovery and cold typed returns", NativeCardEffectEpisodeRecoveryChecks.RealRecastRepeatsBoundSelfRecoveryWithoutAnotherUseOrRescue),
    ("Native trick continuation: owning use identity stages and live roles", NativeTrickContinuationChecks.OriginalUseIdentityAndIssuedStagesSurviveLiveRoleChanges),
    ("Native material claims: actual deliveries owners and retirement rights", NativeMaterialClaimChecks.DeliveriesKeepOriginalOwnersAndRetirementBoundaries),
    ("Native material claims: accepted ownership native handoffs and retained reads", NativeMaterialClaimChecks.AcceptedClaimsAndNativeHandoffsKeepOriginalOwnership),
    ("Native material retirement: actual payments destruction and original Processing rights", NativeMaterialRetirementChecks.PaymentsAndDestructionKeepOriginalRetirementRights),
    ("Native cursor suspension: original owners independent intervals and exact release", NativeCursorSuspensionChecks.OriginalOwnersKeepIndependentIssuedIntervals),
    ("program recovery receipts preserve original requests applications and typed child returns", ProgramRecoveryReceiptChecks.OriginalRequestsAndApplicationsOwnTypedChildren),
    ("OL Gao Lan Xizhen: paid Dodge waits for actual Qingxian before Draw cold", OlGaoLanXizhenRecoveryOrderChecks.PaidDodgeWaitsForActualQingxianBeforeDrawCold),
    ("OL Gao Lan Xizhen: ending Slash response cannot pay Play reward cold", OlGaoLanXizhenRecoveryOrderChecks.EndingSlashDoesNotPayPlayXizhenCold),
    ("OL Gao Lan Xizhen: inserted Play response cannot pay earlier Play reward cold", OlGaoLanXizhenRecoveryOrderChecks.InsertedPlayDoesNotPayEarlierPlayXizhenCold),
    ("OL Gao Lan Xizhen: direct trick response pays but foreign counterspell reply does not cold", OlGaoLanXizhenRecoveryOrderChecks.DirectTrickReplyPaysButCounterToForeignNullificationDoesNotCold),
    ("OL Gao Lan Xizhen: own counterspell receives its direct reply over foreign root cold", OlGaoLanXizhenRecoveryOrderChecks.ReplyToGaoLanNullificationPaysWithForeignRootCold),
    ("Native recovery receipts: actual applications materials and original rescue identity", NativeCardRecoveryReceiptChecks.ActualApplicationsOwnNativeReturnsAndRescueIdentity),
    ("runtime metadata validates shared module declarations with bounded allocations", ProgramRuntimeModuleChecks.MetadataValidationReusesModulesWithBoundedAllocations),
    ("program catalog validation metadata preserves candidates ordering and reflection fallbacks", ProgramCatalogValidationChecks.MetadataCandidatesPreserveCatalogContractsAndFallbacks),
    ("match execution loop preserves human child and safety boundaries", MatchExecutionBoundaryChecks.IndependentLoopPreservesHumanChildAndSafetyBoundaries),
    ("resolution scheduler preserves issued parents and lifecycle order", MatchExecutionBoundaryChecks.IndependentSchedulerPreservesIssuedParentsAndLifecycleOrder),
    ("Wushuang balance: opening quality and mode exclusions preserve native rules cold", WushuangModeChecks.OpeningQualityAndBalanceExclusionsPreserveNativeRulesCold),
    ("Feng Lin Kuai AI: private Shenshi observation and exact gift cold", FengLinKuaiChecks.ShenshiAiRoutesPrivateObservationAndExactGiftCold),
    ("Classic Shenshi: paid Yang gift keeps original damage after source loss cold", ClassicShenshiPaidGiftChecks.YangGiftKeepsOriginalDamageAfterSourceLossCold),
    ("Duan Jiong: purchased equipment keeps exact discarded payment and child cold", WushuangModeChecks.SaoguPurchasedEquipmentKeepsOriginalDiscardAndPaidChildCold),
    ("Wushuang mode: Yinbing mixed storage exact destroyed equipment cold", WushuangModeChecks.YinbingMixedStorageKeepsDestroyedShopPaymentCold),
    ("Zhiyan: moved draw does not reveal equip or charge former recipient cold", ZhiyanAvailableDrawChecks.DrawMovedByRealChildDoesNotRevealEquipOrChargeItsFormerRecipientCold),
    ("Bound filter: available-source opt-in retains strict default", ZhiyanAvailableDrawChecks.FilterOptInPreservesStrictDefaultAndRejectsInvalidFlag),
    ("Wushuang AI refinement: draw before spending ordinary Slash", WushuangAiDrawPreparationChecks.DrawBeforeSpendingTheOnlyNonLethalSlashWithoutGuessingNewCards),
    ("Wushuang AI refinement: draw keeps lethal wine equipment and reserve", WushuangAiDrawPreparationChecks.DrawPreparationPreservesPublicLethalWineAndEquipmentLethal),
    ("Wushuang AI refinement: deferred shop debt and reliable slots", WushuangAiShopChecks.DeferredPhaseShopPricesActualRecipientDebtAndKeepsReliableSlots),
    ("Wushuang AI refinement: public deferred targets and native payment cold", WushuangModeChecks.DeferredPhaseHintsDriveActualTargetsAndNativePaymentCold),
    ("Shi Tai Shi Ci: Zhenfeng recovery returns through actual health child cold", ShiTaiShiCiChecks.ZhenfengRecoveryPaysOnceAndReturnsAfterHealthChildCold),
    ("Card Overseas Shi Tai Shi Ci: Zhanlie option budgets and slash rewards cold", ShiTaiShiCiChecks.OverseasZhanlieOptionBudgetsAndNativeRewardsCold),
    ("Fu Rong terminal: lethal use and real Leiji retaliation finish paid ancestor cold", FuRongTerminalReturnChecks.LethalUseAndRealLeijiRetaliationFinishPaidAncestorCold),
    ("Attributed markers: acquired Qiangxi source-less payment preserves owner rewards and sourced hit cold", SourceLessAttributedMarkerChecks.AcquiredQiangxiSourceLessPaymentSkipsSourceMarkersButPreservesOwnerRewardsAndHitCold),
    ("Shi Zhou Yu: Chiyun fire returns to original paid frame cold", ZhouYuChecks.ChiyunFireOptionReturnsToOriginalPaidFrameAfterCold),
    ("Wushuang mode: Qixi exact destroyed shop material finish cold", WushuangModeChecks.PurchasedBlackEquipmentQixiFinishesItsExactDestroyedPaymentCold),
    ("Wushuang AI loss review: judgment beneficiaries, outcomes and payment", WushuangAiShopChecks.LossReviewJudgmentTracksBeneficiarySingleOutcomeAndPayment),
    ("Wushuang AI loss review: choice controller, eligibility and deferred debt", WushuangAiShopChecks.LossReviewChoicesUseControllerEligibilityAndNetDeferredDebt),
    ("Wushuang AI loss review: singleton chain and current acquired synergy", WushuangAiLossReviewBattleChecks.CurrentDuelRecastsEmptyChainButPreservesOwnedSynergyAndLegacyThoughts),
    ("Wushuang AI loss review: independent Guding lethal preparation", WushuangAiLossReviewBattleChecks.CurrentDuelPreparesIndependentGudingLethalAndRejectsUnsupportedPlans),
    ("Wushuang mode: foreign Zuoxing native fixed seven maximum payment cold", WushuangModeChecks.HappyZuoxingForeignRecipientPaysNativeFixedSevenMaximumCold),
    ("Mobile Shen Jiang Wei: Shenpei exact nested dying and original entry cold", MobileShenJiangWeiChecks.ShenpeiThunderOwnsNestedDyingAndReturnsOriginalEntryCold),
    ("Shen Cao Pi: Yinzhi Spear complete material pair cold", CardGame.Core.Tests.ShenCaoPiChecks.YinzhiZhangbaUsesOnlyPublishedCompleteNewMaterialPairCold),
    ("Shen Cao Pi: Yinzhi prelude cancellation and actual start expiry", CardGame.Core.Tests.ShenCaoPiChecks.YinzhiPreludeExemptionRestoresAfterCancellationAndEndsAfterRealStart),
    ("Program invocation: borrowed damage draw scope cold", CardGame.Core.Tests.ShenCaoPiChecks.BorrowedDamageInvocationStaysWindowBoundThroughNativeDrawCold),
    ("Wushuang mode: max HP base yields to real Jigong and expires cold", WushuangModeChecks.MaxHpBaseYieldsToRealJigongTurnDamageAndExpiresCold),
    ("Wushuang mode: Xianniang real shop destruction receipt cold", WushuangModeChecks.XianniangCountsOnlyReceivedCardsWhenNativeShopEquipmentIsDestroyedCold),
    ("Wushuang mode: Suishi exact destroyed shop material return cold", WushuangModeChecks.SuishiReturnsItsExactDestroyedNativeShopMaterialCold),

    ("Wushuang mode: Suji exact native shop equipment payment cold", WushuangModeChecks.SujiPaysExactNativeShopEquipmentAndReturnsOnceCold),
    ("Mobile Shen Cao Cao: Guixin exact phantom gain and destruction tail cold", MobileShenCaoCaoChecks.GuixinKeepsRealForeignPhantomGainAndExactDestructionTailCold),
    ("Yang Fu: lethal native Slash completes exact paid ancestor cold", YangFuChecks.SuyiLethalNativeSlashCompletesExactPaidAncestorCold),
    ("OL Yang Fu Bingzhong: added Duel target receives Sheyan cold", OlYangFuBingzhongAddedTargetChecks.BingzhongAddedDuelTargetReceivesSheyanCold),
    ("Wushuang mode: Huomo Dodge exact destroyed equipment response cold", WushuangModeChecks.HuomoDodgeRetainsExactDestroyedEquipmentResponsePaymentCold),
    ("Wushuang mode: Jiqiao exact destroyed shop equipment cold", WushuangModeChecks.JiqiaoCountsExactDestroyedShopEquipmentAndCompletesRevealCold),
    ("Wushuang mode: selected equipment return exact destruction cold", WushuangModeChecks.SelectedEquipmentReturnStopsAfterExactNativeDestructionCold),
    ("Wushuang skills A: Jinzhi response excludes Funan discard cost cold", WushuangOfficialSkillsAChecks.JinzhiVirtualResponseCannotBeTakenAsFunanDiscardMaterialCold),
    ("Ordinary Xun Chen: Fenglve current pindian gift pending and cold", OrdinaryXunChenChecks.FenglveGiftsItsExactCurrentPindianCardPendingAndCold),
    ("OL Xun Chen Moushi: paid gift survives foreign Play damage until recipient Play cold", OlXunChenMoushiActualPlayChecks.PaidMoushiSurvivesForeignSlashUntilRecipientsActualPlayCold),
    ("OL Xun Chen Moushi: paid gift expires on the recipient's skipped actual turn cold", OlXunChenMoushiActualPlayChecks.PaidMoushiExpiresWhenRecipientsNextActualTurnSkipsPlayCold),
    ("OL Liang Xing Luelve: counter Slash keeps a distinct native action cold", OlLiangXingLuelveActionChecks.LuelveCounterSlashAndLaterPhysicalUsesHaveDistinctActionsCold),
    ("OL Wei Zi Yuanzi: only actual delivery arms the Preparation actor cold", OlWeiZiYuanziDeliveryChecks.YuanziRequiresDeliveryToTheOriginalPreparationActorCold),
    ("OL Sima Lang Junbing: the native exchange returns only actual deliveries cold", OlSimaLangJunbingDeliveryChecks.JunbingReturnsOnlyTheHandActuallyDeliveredCold),
    ("OL Deng Zhi Sujian: protected old Basic is not discard payment but can be given cold", OlDengZhiSujianDiscardEligibilityChecks.ProtectedOldBasicStaysOutOfDiscardBudgetAndCanBeGivenCold),
    ("OL Rui Ji Qingliang: the whole effective suit pays the original defense cold", OlRuiJiQingliangSuitChecks.QingliangDiscardsTheWholeEffectiveSuitCold),
    ("Wushuang skills B: Dingan exact second Slash nested damage cold", WushuangSkillsBChecks.DinganDamagesDuringExactSecondSlashAndReturnsCold),
    ("Anniversary Yan Xiang: exhausted true use quota filters ending plans cold", AnniversaryYanXiangChecks.EndingNativePlansRespectExhaustedTrueUseQuotaCold),
    ("Anniversary Yan Xiang Yuzheng: foreign native draw after prior movement returns cold", AnniversaryYanXiangChecks.ForeignNativeDrawAfterPriorMovementReturnsCold),
    ("Anniversary Han Song Shuaiyan: foreign Discard draw returns original Zenrun replacement cold", AnniversaryHanSongShuaiyanDrawChecks.ForeignDiscardDrawReturnsOriginalZenrunReplacementCold),
    ("Anniversary Han Song Shuaiyan: equal-hand foreign native Draw offers before returning cold", AnniversaryHanSongForeignDrawEndChecks.EqualHandForeignNativeDrawOffersShuaiyanBeforeReturningCold),
    ("Anniversary Wang Chang Kaiji: Yang native Draw returns after prior movement cold", AnniversaryWangChangKaijiDrawChecks.YangNativeDrawReturnsAfterPriorMovementCold),
    ("Anniversary Qiao Rui Aishou: ending Zenrun replacement returns without Ai marks cold", AnniversaryQiaoRuiAishouDrawReplacementChecks.EndingZenrunReplacementReturnsWithoutAiMarksCold),
    ("Mobile Yaozhuo: Jiezi returns through the skipped Shuangshu Draw cold", MobileYaozhuoShuangshuChecks.WonYaozhuoReturnsThroughJieziBeforeNaturalDrawCold),
    ("Anniversary Cui Lie Zijue: two paid Play leases return separate draws from one reveal cold", AnniversaryCuiLiePindianTargetChecks.TwoPaidZijueLeasesReturnSeparateDrawsFromOneRevealCold),
    ("Zhang Yan: converted counterspell returns before independent Suji cold", ZhangYanChecks.ConvertedCounterspellReturnsBeforeIndependentSujiUseCold),
    ("Happy Shen Da Xiao Qiao: undefined Wushuang HP and scalar limit cold", CardGame.Core.Tests.HappyShenDaXiaoQiaoChecks.WushuangFactsPreserveUndefinedSisterHpAndRejectScalarLimitCold),

    ("Round first category: declarations, responders and shared trick category", FirstCategoryRoundChecks.Categories),
    ("Round first category: replacement and rollback of the round boundary", FirstCategoryRoundChecks.RoundBoundary),
    ("OL Jie Xin Xianying: Caishi stacks once per category before round reset", OlJieXinXianyingChecks.Categories),
    ("OL Jie Xin Xianying: Caishi ties for highest and suppresses through this turn", OlJieXinXianyingChecks.Healing),
    ("OL Jie Xin Xianying: Caishi lower limit and declined recovery", OlJieXinXianyingChecks.Refusal),
    ("OL Jie Xin Xianying: Caishi distinguishes Dodge use from a played Slash", OlJieXinXianyingChecks.Responses),
    ("OL Jie Xin Xianying: public reveal order, private choice and two uses", OlJieXinXianyingChecks.RevealOrder),
    ("OL Jie Xin Xianying: name alone grants a phase use and resets", OlJieXinXianyingChecks.NameWithoutColor),
    ("OL Jie Xin Xianying: color alone discards only from the chosen opponent", OlJieXinXianyingChecks.ColorWithoutName),
    ("OL Jie Xin Xianying: short and empty hands", OlJieXinXianyingChecks.ShortHand),
    ("OL Jie Xin Xianying: reject altered rewards and usage", OlJieXinXianyingChecks.Loader),
    ("OL Jie Xin Xianying: AI uses both skills and replays all seats", OlJieXinXianyingChecks.Ai),
    ("OL Jie Cao Jie: mixed Shouxi payment and delayed refill", OlJieCaoJieChecks.Miss),
    ("OL Jie Cao Jie: an actual hit removes the refill", OlJieCaoJieChecks.Hit),
    ("OL Jie Cao Jie: Shouxi no cost and decline before Duel", OlJieCaoJieChecks.Eligibility),
    ("OL Jie Cao Jie: rescue the attacker before Dodge", OlJieCaoJieChecks.Rescue),
    ("OL Jie Cao Jie: Barrage damage to others does not cancel the refill", OlJieCaoJieChecks.AreaDamage),
    ("OL Jie Cao Jie: Slash and Duel share the same turn quota", OlJieCaoJieChecks.Quota),
    ("OL Jie Cao Jie: non-damage trick and refill to Huimin limit", OlJieCaoJieChecks.RaisedLimit),
    ("OL Jie Cao Jie: AI payment, Huimin and command replay", OlJieCaoJieChecks.Ai),
    ("OL Jie Cao Jie: Huimin recipients, quota, replay and expiry", OlJieCaoJieChecks.Recipients),
    ("OL Jie Cao Jie: solo Huimin shares the phase quota", OlJieCaoJieChecks.Solo),
    ("OL Jie Cao Jie: loader rejects changed damage and draws", OlJieCaoJieChecks.Loader),
    ("OL Pei Xiu map: sixteen provinces and all sixty-four city effects", OlPeiXiuMapChecks.Atlas),
    ("OL Pei Xiu map: provincial paths and ordered city visits", OlPeiXiuMapChecks.Routes),
    ("OL Pei Xiu map: walls, repeated cells and forced movement", OlPeiXiuMapChecks.Edges),
    ("OL Pei Xiu: Maozhu replenishes only missing suits and opens a map", OlPeiXiuChecks.OpenMap),
    ("OL Pei Xiu: Jinlan completes sixteen maps by command and renews Caifeng", OlPeiXiuChecks.Travel),
    ("OL Pei Xiu: Caifeng pays once per map and samples both piles", OlPeiXiuChecks.Caifeng),
    ("OL Pei Xiu: Jinlan accepts own turn response uses only", OlPeiXiuChecks.Responses),
    ("OL Pei Xiu: all-AI map skills and replay", OlPeiXiuChecks.Ai),
    ("OL Pei Xiu: loader guards map triggers and exchange", OlPeiXiuChecks.Loader),
    ("OL Pei Xiu grants: province and city searches", OlPeiXiuChecks.MapCards),
    ("OL Pei Xiu grants: passive rules, triggers and modifiers", OlPeiXiuChecks.Passives),
    ("OL Pei Xiu grants: recovery and maximum HP", OlPeiXiuChecks.Health),
    ("OL Pei Xiu grants: choosing hidden cards and giving in one batch", OlPeiXiuChecks.MapHands),
    ("OL Pei Xiu grants: private selection, active grant and actual expiry", OlPeiXiuChecks.Grants),
    ("OL Pei Xiu grants: existing skill sources survive expiry", OlPeiXiuChecks.RepeatedGrant),
    ("OL Pei Xiu grants: private and shared draws on acquisition", OlPeiXiuChecks.MapDraws),
    ("OL Pei Xiu grants: full hand, weapon and mixed exchange costs", OlPeiXiuChecks.MapExchange),
    ("OL Pei Xiu rewards: hand exchange, gift and recovery", OlPeiXiuChecks.Transfers),
    ("OL Pei Xiu rewards: health costs, damage and rescue", OlPeiXiuChecks.Vitality),
    ("OL Pei Xiu rewards: private top and bottom ordering", OlPeiXiuChecks.Langya),
    ("OL Pei Xiu rewards: Donghai next draw phase", OlPeiXiuChecks.Donghai),
    ("OL Pei Xiu rewards: Xuzhou off-turn uses", OlPeiXiuChecks.Xuzhou),
    ("OL Pei Xiu rewards: Xuchang attack range", OlPeiXiuChecks.Xuchang),
    ("OL Pei Xiu rewards: response restrictions, fire injury and Slash", OlPeiXiuChecks.Combat),
    ("OL Pei Xiu provinces: recasts and recovery", OlPeiXiuChecks.Recast),
    ("OL Pei Xiu provinces: hidden and simultaneous discards", OlPeiXiuChecks.Discards),
    ("OL Pei Xiu provinces: real and virtual card uses", OlPeiXiuChecks.Uses),
    ("OL Pei Xiu provinces: Yuzhou chain before recovery", OlPeiXiuChecks.Yuzhou),
    ("OL Pei Xiu provinces: Yongzhou post-draw hand limit", OlPeiXiuChecks.Yongzhou),
    ("OL Pei Xiu provinces: Zangke damage source and pair", OlPeiXiuChecks.Zangke),
    ("OL Pei Xiu provinces: Fuling foreign equipment discard", OlPeiXiuChecks.Fuling),
    ("OL Pei Xiu provinces: Ningzhou Slash and HP loss", OlPeiXiuChecks.Ningzhou),
    ("OL Pei Xiu provinces: Zhuti elemental damage replacement", OlPeiXiuChecks.Zhuti),
    ("OL Pei Xiu map rules: judgments and duels", OlPeiXiuChecks.Contests),
    ("OL Pei Xiu map rules: field and top deck", OlPeiXiuChecks.Placement),
    ("OL Pei Xiu map rules: targets and completed cards", OlPeiXiuChecks.Targets),
    ("OL Pei Xiu map rules: dying damage cards", OlPeiXiuChecks.Dying),
    ("OL Pei Xiu map rules: next use and original hand", OlPeiXiuChecks.Permissions),
    ("OL Pei Xiu map rules: Jingzhao reciprocal immunity", OlPeiXiuChecks.Jingzhao),
    ("OL Pei Xiu map rules: Qixian recast use", OlPeiXiuChecks.Qixian),
    ("OL Pei Xiu map rules: Chiwen Pendant equipment", ChiwenPendantChecks.Equipment),
    ("OL Pei Xiu map rules: generated city treasures", OlPeiXiuChecks.Treasures),
    ("OL Pei Xiu map rules: public map status", OlPeiXiuChecks.Projection),
    ("OL Pei Xiu map rules: redirected Slash protection", OlPeiXiuChecks.RedirectedSlash),
    ("Wiki editions: Shi Lou Gui", CardShiLouGuiChecks.Variants),
    ("Wiki editions: Jie Zhuge Zhan", JieZhugeZhanChecks.Rules),
    ("Wiki editions: Jie Zhang Liang", CardJieZhangLiangChecks.Rules),
    ("Wiki editions: Jie Du Ji Andong", CardJieDuJiAndongChecks.Rules),
    ("Wiki editions: Jie Du Ji Yingshi", CardJieDuJiChecks.Yingshi),
    ("Wiki roster: SP Taishi Ci and Jie SP Taishi Ci", CardSpTaishiCiChecks.Rules),
    ("Wiki roster: Jie Cai Yong", CardJieCaiYongChecks.Rules),
    ("Wiki roster: Jie SP Huang Yueying", CardJieSpHuangYueyingChecks.Rules),
    ("Wiki roster: Mini Bu Zhi", CardMiniBuZhiChecks.Rules),
    ("More wiki: Gan Fu Ren", CardGanFuRenChecks.Rules),
    ("More wiki: Jiang Wan Fei Yi", CardJiangWanFeiYiChecks.Rules),
    ("More wiki: Ji Ling", CardJiLingChecks.Rules),
    ("More wiki: Jiang Qin", CardJiangQinChecks.Rules),
    ("More wiki: Shangyi discards the last two cards before Shoucheng", CardJiangQinChecks.EmptyHandBatch),
    ("More wiki: Off-turn hand loss rejects ambiguous source declarations", CardJiangWanFeiYiChecks.Loader),
    ("Wiki collection: Ma Teng", CardMaTengChecks.Rules),
    ("Wiki collection: Chen Wu Dong Xi", CardChenWuDongXiChecks.Rules),
    ("Wiki collection: Lei Tong", CardLeiTongChecks.Rules),
    ("Wiki collection: Mi Fu Ren", CardMiFuRenChecks.Rules),
    ("Wiki collection: Li Jue Guo Si", CardLiJueGuoSiChecks.Rules),
    ("Wiki collection: Zang Ba", CardZangBaChecks.Rules),
    ("Wiki collection: Wu Pu", CardWuPuChecks.Rules),
    ("Wiki collection: Zong Yu", CardZongYuChecks.Rules),
    ("Wiki collection: Gongsun Du", CardGongSunDuChecks.Rules),
    ("Wiki collection: Chen Gui", CardChenGuiChecks.Rules),
    ("Wiki collection: Zhang Kai", CardZhangKaiChecks.Rules),
    ("Wiki collection: Wei Wen Zhuge Zhi", CardWeiWenZhugeZhiChecks.Rules),
    ("Wiki collection: Zhang Xuan", CardZhangXuanChecks.Rules),
    ("Wiki collection: Xiang Lang", CardXiangLangChecks.Rules),
    ("Wiki collection: Zhao Ang", CardZhaoAngChecks.Rules),
    ("Wiki collection: Bian Yue", CardBianYueChecks.Rules),
    ("Wiki collection: Kong Rong", CardKongRongChecks.Rules),
    ("Wiki collection: Tian Feng", CardTianFengChecks.Rules),
    ("Wiki collection: Cai Mao Zhang Yun", CardCaiMaoZhangYunChecks.Rules),
    ("Wiki collection: Dong Cheng", CardDongChengChecks.Rules),
    ("Shan Liu Hong: limited grant to a single beneficiary", ShanLiuHongChecks.ShenchongGrant),
    ("Shan Liu Hong: separate beneficiary and killer at death", ShanLiuHongChecks.ShenchongDeath),
    ("Shan Liu Hong: Bahu draw and Slash limit with Feiyang clearance", ShanLiuHongChecks.FeiyangPayment),
    ("Shan Liu Hong: insufficient payment keeps normal judgment", ShanLiuHongChecks.FeiyangShortfall),
    ("Shan Liu Hong: the Qun drawer owns the optional draw", ShanLiuHongChecks.JulianDraws),
    ("Shan Liu Hong: ending collection from Qun seats only", ShanLiuHongChecks.JulianCollect),
    ("Shan Liu Hong: printed lord skill stays inactive for a Rebel", ShanLiuHongChecks.JulianNonLord),
    ("Shan Liu Hong: private opinions, double vote, group recovery and draw cap", ShanLiuHongChecks.Opinions),
    ("Shan Liu Hong: HP loss resumes after a real dying rescue", ShanLiuHongChecks.Rescue),
    ("Shan Liu Hong: reject changed votes, phase windows and payments", ShanLiuHongChecks.Loader),
    ("Shan Liu Hong: AI discussion and replay", ShanLiuHongChecks.Ai),
    ("Shan Liu Hong: empty hand and tied opinions count participants separately", ShanLiuHongChecks.Tie),
    ("Shan Zhu Jun: opaque slots and one revealed Dodge", ShanZhuJunChecks.FendiDodge),
    ("Shan Zhu Jun: maximum HP reveal, damage and Jujiang", ShanZhuJunChecks.FendiGain),
    ("Shan Zhu Jun: reject unrelated triggers and discard bindings", ShanZhuJunChecks.Loader),
    ("Shan Zhu Jun: Wushuang collects from hand and discard", ShanZhuJunChecks.DoubleDodge),
    ("Shan Zhu Jun: only shown Peach can rescue its holder", ShanZhuJunChecks.Rescue),
    ("Shan Zhu Jun: Longdan uses the revealed physical Slash", ShanZhuJunChecks.Conversion),
    ("Shan Zhu Jun: Bazhen cannot supply a cardless Dodge", ShanZhuJunChecks.Armor),
    ("Shan Zhu Jun: all AI use and replay", ShanZhuJunChecks.Ai),
    ("Shan Zhu Jun: reject duplicate slots and expire before the next Slash", ShanZhuJunChecks.Expiry),
    ("Shan Zhu Jun: multi-target Slash never opens the reveal", ShanZhuJunChecks.MultiTarget),
    ("Shan Zhu Jun: Jujiang grants the active player extra Slashes", ShanZhuJunChecks.JujiangGifts),
    ("Shan Zhu Jun: Jujiang excludes Draw and retains unused offers", ShanZhuJunChecks.JujiangDraws),
    ("Mou Zhang Rang: native Slash and Duel responses", MouZhangRangChecks.LucunPlay),
    ("Mou Zhang Rang: per-round charges and names", MouZhangRangChecks.LucunRounds),
    ("Mou Zhang Rang: Peach and Alcohol rescue", MouZhangRangChecks.LucunRescue),
    ("Mou Zhang Rang: turn-end removal and draw", MouZhangRangChecks.LucunPileTurn),
    ("Mou Zhang Rang: largest hand among targets", MouZhangRangChecks.LucunPileTargets),
    ("Mou Zhang Rang: reset and random acquisition", MouZhangRangChecks.TuishengPreparation),
    ("Mou Zhang Rang: limited rescue and pile", MouZhangRangChecks.TuishengDying),
    ("Mou Zhang Rang: all AI use and replay", MouZhangRangChecks.Ai),
    ("Mou Zhang Rang: reject altered use, pile and limited bindings", MouZhangRangChecks.Loader),
    ("Mou Zhang Rang: virtual Qizheng damage and collection", MouZhangRangChecks.LucunAmbush),
    ("Mou Zhang Rang: Borrowed Sword virtual Slash", MouZhangRangChecks.LucunBorrowed),
    ("Mou Zhang Rang: Qinglong follow-up use", MouZhangRangChecks.LucunQinglong),
    ("Mou Zhang Rang: requested Slash and parent return", MouZhangRangChecks.LucunTiaoxin),
    ("Mou Zhang Rang: ordered targets finish before collection", MouZhangRangChecks.LucunOrdered),
    ("Mou Zhang Rang: opaque hand reveal before collection", MouZhangRangChecks.LucunReveal),
    ("Clan Lu Yu Sheng: Shixi records a suit and issues native Duel", ClanLuYuShengChecks.ShixiDuel),
    ("Clan Lu Yu Sheng: Shixi retains first name and pays equipment", ClanLuYuShengChecks.ShixiSuits),
    ("Clan Lu Yu Sheng: Shixi rechecks hand and range after the cost", ClanLuYuShengChecks.ShixiTargets),
    ("Clan Lu Yu Sheng: Shixi blind reveal with Unexpected Assault", ClanLuYuShengChecks.ShixiAssault),
    ("Clan Lu Yu Sheng: Shixi records distinct suited tricks independently", ClanLuYuShengChecks.ShixiDistinct),
    ("Clan Lu Yu Sheng: validate declarations, gifts and field losses", ClanLuYuShengChecks.Loader),
    ("Clan Lu Yu Sheng: Jianbai keeps a suit and recasts all others", ClanLuYuShengChecks.JianbaiKeep),
    ("Clan Lu Yu Sheng: Jianbai counts uses and responses by turn", ClanLuYuShengChecks.JianbaiResponse),
    ("Clan Lu Yu Sheng: Zelie tracks Lu field zones", ClanLuYuShengChecks.ZelieField),
    ("Clan Lu Yu Sheng: Zelie follows the next draw or discard once", ClanLuYuShengChecks.ZelieFollowup),
    ("Clan Lu Yu Sheng: Zelie follows shortened program discards", ClanLuYuShengChecks.ZelieProgramDiscards),
    ("Clan Lu Yu Sheng: all AI use and replay", ClanLuYuShengChecks.Ai),
    ("OL Huangfu Song: validate preparation and conversion bindings", OlHuangfuSongChecks.Loader),
    ("OL Huangfu Song: Yanjing counts natural phase slots after fire damage", OlHuangfuSongChecks.YanjingPhases),
    ("OL Huangfu Song: Fenyue alternates after real turns and uses a card", OlHuangfuSongChecks.FenyueCycle),
    ("OL Huangfu Song: Fenyue checks damage and legal use", OlHuangfuSongChecks.FenyueDamage),
    ("OL Huangfu Song: Yanjing samples HP after rescue or death", OlHuangfuSongChecks.YanjingRescue),
    ("OL Huangfu Song: Fenyue clears prior elemental damage", OlHuangfuSongChecks.FenyueReset),
    ("OL Huangfu Song: Fenyue uses Peach, equipment or a trick", OlHuangfuSongChecks.FenyueMaterials),
    ("OL Huangfu Song: all AI activation and replay", OlHuangfuSongChecks.Ai),
    ("Mobile Ji Zhang Liao: validate response and damage contracts", MobileJiZhangLiaoChecks.Loader),
    ("Mobile Ji Zhang Liao: Chonglei hand identity and allied Yue Jin", MobileJiZhangLiaoChecks.ChongleiIdentity),
    ("Mobile Ji Zhang Liao: Chonglei Duel response pairs", MobileJiZhangLiaoChecks.ChongleiDuel),
    ("Mobile Ji Zhang Liao: Chonglei answers a forced Slash", MobileJiZhangLiaoChecks.ChongleiBorrowed),
    ("Mobile Ji Zhang Liao: Chonglei play phase limit", MobileJiZhangLiaoChecks.ChongleiLimit),
    ("Mobile Ji Zhang Liao: Dangshi shared round choices", MobileJiZhangLiaoChecks.DangshiRound),
    ("Mobile Ji Zhang Liao: Dangshi and allied Li Dian", MobileJiZhangLiaoChecks.DangshiHeyu),
    ("Mobile Ji Zhang Liao: simultaneous allied Heyu effects", MobileJiZhangLiaoChecks.HeyuAllies),
    ("Mobile Ji Zhang Liao: AI match and command replay", MobileJiZhangLiaoChecks.Ai),
    ("Mobile Ji Yue Jin: validate Slash editions", MobileJiYueJinChecks.Loader),
    ("Mobile Ji Yue Jin: Xianjian draw and private discard", MobileJiYueJinChecks.XianjianDraw),
    ("Mobile Ji Yue Jin: Xianjian empty equipment slot", MobileJiYueJinChecks.XianjianEquip),
    ("Mobile Ji Yue Jin: converted Slash and claimed material", MobileJiYueJinChecks.Materials),
    ("Mobile Ji Yue Jin: Zherui holder chooses", MobileJiYueJinChecks.Zherui),
    ("Mobile Ji Yue Jin: Zherui loss and Heyu with Li Dian", MobileJiYueJinChecks.ZheruiLoss),
    ("Mobile Ji Yue Jin: Heyu unused branch", MobileJiYueJinChecks.HeyuExtra),
    ("Mobile Ji Yue Jin: AI placement and replay", MobileJiYueJinChecks.Ai),
    ("Mobile Ji Li Dian: validate shared trigger contracts", MobileJiLiDianChecks.Loader),
    ("Mobile Ji Li Dian: Duanjin actual use and response", MobileJiLiDianChecks.DuanjinUse),
    ("Mobile Ji Li Dian: Duanjin alliance and original discard entry", MobileJiLiDianChecks.DuanjinAlliance),
    ("Mobile Ji Li Dian: Kaigong concealed opponent slots and both exchange zones", MobileJiLiDianChecks.KaigongForeign),
    ("Mobile Ji Li Dian: Kaigong one card or insufficient suits", MobileJiLiDianChecks.KaigongSmall),
    ("Mobile Ji Li Dian: Kaigong alliance and Slash quota", MobileJiLiDianChecks.KaigongAlliance),
    ("Mobile Ji Li Dian: Kaigong outside the turn and damage return", MobileJiLiDianChecks.KaigongOffTurn),
    ("Mobile Ji Li Dian: Kaigong ignores quota but keeps range", MobileJiLiDianChecks.KaigongPastLimit),
    ("Mobile Ji Li Dian: AI exchange and replay", MobileJiLiDianChecks.Ai),
    ("Mobile SP Sun Ce: Liantao refusal, color miss and turn expiry", MobileSpSunCeChecks.NoMatch),
    ("Mobile SP Sun Ce: Liantao physical Duel series and exact reward", MobileSpSunCeChecks.Series),
    ("Mobile SP Sun Ce: Liantao stops after either participant enters dying", MobileSpSunCeChecks.Dying),
    ("Mobile SP Sun Ce: Liantao reveal draws stay out of the series", MobileSpSunCeChecks.RevealDraw),
    ("Mobile SP Sun Ce: identity and Wushuang continue past Nullification", MobileSpSunCeChecks.NullifiedFirst),
    ("Mobile SP Sun Ce: AI uses Liantao and replays", MobileSpSunCeChecks.Ai),
    ("Mobile Meng Da: loader pairs prediction and delivery windows", MobileMengDaChecks.Loader),
    ("Mobile Meng Da: Jili private numbers, attack range and actual round reset", MobileMengDaChecks.JiliRound),
    ("Mobile Meng Da: Jili shortfall draws four minus the prediction", MobileMengDaChecks.JiliDraw),
    ("Mobile Meng Da: Jili exact prediction gives a single Shishu batch", MobileMengDaChecks.JiliGift),
    ("Mobile Meng Da: Jili short payment and mandatory Shishu discard", MobileMengDaChecks.JiliShortGift),
    ("Mobile Meng Da: Jili excess offers a range-free Slash", MobileMengDaChecks.JiliSlash),
    ("Mobile Meng Da: Shishu receives Snatch through processing", MobileMengDaChecks.ShishuSnatch),
    ("Mobile Meng Da: Shishu delivery groups and disjoint categories", MobileMengDaChecks.ShishuBatch),
    ("Mobile Meng Da: AI game ends and replays", MobileMengDaChecks.Ai),
    ("Mobile Sima Zhou: loader validates target cap and optional draw replacement", MobileSimaZhouChecks.Loader),
    ("Mobile Sima Zhou: Bifeng withdraws the only Slash target", MobileSimaZhouChecks.BifengSlash),
    ("Mobile Sima Zhou: Bifeng settles direct responses once after the whole use", MobileSimaZhouChecks.BifengGroup),
    ("Mobile Sima Zhou: Bifeng checks the four-target limit", MobileSimaZhouChecks.BifengLimit),
    ("Mobile Sima Zhou: Bifeng retains the order of a group Slash", MobileSimaZhouChecks.BifengMultiSlash),
    ("Mobile Sima Zhou: Bifeng recognizes Borrowed Sword principal targets", MobileSimaZhouChecks.BifengPaired),
    ("Mobile Sima Zhou: Bifeng returns after dying rescue", MobileSimaZhouChecks.BifengDying),
    ("Mobile Sima Zhou: Bifeng and Suwang include implicit self targets", MobileSimaZhouChecks.BifengSelf),
    ("Mobile Sima Zhou AI: complete match and replay", MobileSimaZhouChecks.Ai),
    ("Mobile Sima Zhou: Suwang stores a public pile and replaces Draw", MobileSimaZhouChecks.SuwangDraw),
    ("Mobile Sima Zhou: Suwang counts actual damage separately from HP loss", MobileSimaZhouChecks.SuwangDamage),
    ("Mobile Star Wang Lang: loader validates both directions and prediction cost", MobileStarWangLangChecks.Loader),
    ("Mobile Star Wang Lang: Fuyu repeats or cancels the original use and compares results", MobileStarWangLangChecks.Fuyu),
    ("Mobile Star Wang Lang: Fuyu repeats Duel without a second use and needs a remaining hand card", MobileStarWangLangChecks.FuyuTrick),
    ("Mobile Star Wang Lang: Fuyu identifies the principal Borrowed Sword target", MobileStarWangLangChecks.FuyuPaired),
    ("Mobile Star Wang Lang: Fuyu directions have independent turn quotas", MobileStarWangLangChecks.FuyuBothDirections),
    ("Mobile Star Wang Lang: Zhanshi private choices and three cards for the winner", MobileStarWangLangChecks.Zhanshi),
    ("Mobile Star Wang Lang: Zhanshi follows the paid Shenduan maximum", MobileStarWangLangChecks.ZhanshiMaximum),
    ("Mobile Star Wang Lang: Zhanshi preserves the original Tianbian deck entry", MobileStarWangLangChecks.ZhanshiTop),
    ("Mobile Star Wang Lang: Zhanshi counts distinct simultaneous winners", MobileStarWangLangChecks.ZhanshiGroup),
    ("Mobile Star Wang Lang AI: complete match and replay", MobileStarWangLangChecks.Ai),
    ("Mobile Star Ma Dai: loader guards locked triggers and limited action", MobileStarMaDaiChecks.Loader),
    ("Mobile Star Ma Dai: Yinfeng damage rewards and recovery prohibition", MobileStarMaDaiChecks.YinfengChecks),
    ("Mobile Star Ma Dai: Longxiao draws per change and preserves ordinary Slash quota", MobileStarMaDaiChecks.Longxiao),
    ("Mobile Star Ma Dai: Longxiao observes another general gaining maximum HP", MobileStarMaDaiChecks.Increase),
    ("Mobile Star Ma Dai: Juechou range and maximum HP changes", MobileStarMaDaiChecks.Juechou),
    ("Mobile Star Ma Dai AI: complete match and replay", MobileStarMaDaiChecks.Ai),
    ("Anniversary Sima Fu: loader guards phase refill and bottom reveal", AnniversarySimaFuChecks.Loader),
    ("Anniversary Sima Fu: Beiyu puts a whole suit in private order for Duchi", AnniversarySimaFuChecks.BeiyuDuchi),
    ("Anniversary Sima Fu: Duchi self exclusion, mixed colors and turn limit", AnniversarySimaFuChecks.DuchiTurns),
    ("Anniversary Sima Fu: whole suit over four and the next ordinary draw", AnniversarySimaFuChecks.WholeHand),
    ("Anniversary Sima Fu AI: complete match and replay", AnniversarySimaFuChecks.Ai),
    ("OL Liu Ye: loader guards Pingyuan, Liaoyi and the equipment skill", OlLiuYeChecks.Loader),
    ("OL Liu Ye: Pingyuan installs, moves or uses a native Slash", OlLiuYeChecks.Pingyuan),
    ("OL Liu Ye: Recast and discard preserve a destroyed chariot payment", OlLiuYeChecks.Recast),
    ("OL Liu Ye: Chariot changes holder, discards and leaves play", OlLiuYeChecks.Chariot),
    ("OL Liu Ye: Liaoyi offers the first use and remembers the actor", OlLiuYeChecks.LiaoyiFirstTarget),
    ("OL Liu Ye: Liaoyi nullifies only its owner's group effect", OlLiuYeChecks.LiaoyiGroup),
    ("OL Liu Ye: Liaoyi applies to own cards including equipment", OlLiuYeChecks.LiaoyiSelf),
    ("OL Liu Ye AI: complete game and command replay", OlLiuYeChecks.Ai),
    ("Mobile Pei Xiu: loader guards locked rank comparison and exchange", MobilePeiXiuChecks.Loader),
    ("Mobile Pei Xiu: Xingtu compares consecutive ranks and exempts exact Slash uses", MobilePeiXiuChecks.Xingtu),
    ("Mobile Pei Xiu: Xingtu checks the exact combined rank of a spear pair", MobilePeiXiuChecks.CombinedRank),
    ("Mobile Pei Xiu: Xingtu crosses turns and separates response uses from plays", MobilePeiXiuChecks.Responses),
    ("Mobile Pei Xiu: Xingtu Wine quota and non-matching materials", MobilePeiXiuChecks.Wine),
    ("Mobile Pei Xiu: Juezhi mixed payment and rank remainder", MobilePeiXiuChecks.Juezhi),
    ("Mobile Pei Xiu AI: Juezhi, complete game and replay", MobilePeiXiuChecks.Ai),
    ("Mobile Cui Yan Mao Jie: loader validates preparation and limited activation", MobileCuiYanMaoJieChecks.Loader),
    ("Mobile Cui Yan Mao Jie: Zhengbi exchange, three zones and permanent growth", MobileCuiYanMaoJieChecks.Zhengbi),
    ("Mobile Cui Yan Mao Jie: Fengying directed Draw Two and extra turn", MobileCuiYanMaoJieChecks.Fengying),
    ("Mobile Cui Yan Mao Jie: Fengying last hand and Nullification", MobileCuiYanMaoJieChecks.FengyingResponses),
    ("Mobile Cui Yan Mao Jie AI: exchange, limited skill and replay", MobileCuiYanMaoJieChecks.Ai),
    ("OL Zhang Man Cheng: loader enforces locked phases and optional judgment", OlZhangManChengChecks.Loader),
    ("OL Zhang Man Cheng: foreign Bagua and expiry before delayed judgment", OlZhangManChengChecks.ForeignJudgment),
    ("OL Zhang Man Cheng: preparation HP, loss, draw, reveal and adjustment", OlZhangManChengChecks.Kuangxin),
    ("OL Zhang Man Cheng: revealed use, judgment, reservation and thunder", OlZhangManChengChecks.Leishi),
    ("OL Zhang Man Cheng AI: finish, restore and replay", OlZhangManChengChecks.Ai),
    ("OL Cao Jin Yu: loader requires all locked triggers and public rewrite states", OlCaoJinYuChecks.Loader),
    ("OL Cao Jin Yu: extra target triggers Chunhui and Qiumu", OlCaoJinYuChecks.AddedTarget),
    ("OL Cao Jin Yu: Chunhui private gift, paired discards and expiry", OlCaoJinYuChecks.Chunhui),
    ("OL Cao Jin Yu: Xiasheng draws or adds a legal target", OlCaoJinYuChecks.Xiasheng),
    ("OL Cao Jin Yu: Qiumu rewrite at dying and black-hand delivery", OlCaoJinYuChecks.Qiumu),
    ("OL Cao Jin Yu: prior target, turn expiry and rewritten Chunhui", OlCaoJinYuChecks.TurnAndColor),
    ("OL Cao Jin Yu AI: finish, restore and replay", OlCaoJinYuChecks.Ai),
    ("Clan Xun Guan: loader requires both complete locked triggers", ClanXunGuanChecks.Loader),
    ("Clan Xun Guan: exchanged counterspell returns to the pending trick", ClanXunGuanChecks.Counterspell),
    ("Clan Xun Guan: private mandatory first black exchange and actual turn reset", ClanXunGuanChecks.Exchange),
    ("Clan Xun Guan: last holder, unlimited Slash and current black discards", ClanXunGuanChecks.Yunying),
    ("Clan Xun Guan: shared clan Daojie cost and recovery", ClanXunGuanChecks.Daojie),
    ("Clan Xun Guan: black response, equipment and delayed trick boundaries", ClanXunGuanChecks.Cards),
    ("Clan Xun Guan AI: settle and replay Dunji", ClanXunGuanChecks.Ai),
    ("OL Wang Ai loader: bound draws and optional actual turn payment", OlWangAiChecks.Loader),
    ("OL Wang Ai: per-point draws and all marked hand payment", OlWangAiChecks.Payment),
    ("OL Wang Ai: actual turn return, self damage and hand reentry", OlWangAiChecks.TurnEnd),
    ("OL Wang Ai: Lianying refill preserves damage after movement cold", OlWangAiChecks.Refill),
    ("OL Wang Ai: shared hand keeps Qinli labels private", OlWangAiChecks.SharedHand),
    ("OL Wang Ai AI: settle and replay Qinli", OlWangAiChecks.Ai),
    ("Mobile Che Li Ji loader: require a miss and awaited discard", MobileCheLiJiChecks.Loader),
    ("Mobile Che Li Ji: follow missed Slashes and count actual uses", MobileCheLiJiChecks.Chase),
    ("Mobile Che Li Ji: living neighbors, distance and discard privacy", MobileCheLiJiChecks.Distance),
    ("Mobile Che Li Ji: Longyin refunds only the original Slash", MobileCheLiJiChecks.Longyin),
    ("Mobile Che Li Ji AI: resolve pursuit and replay", MobileCheLiJiChecks.Ai),
    ("Mobile Su Yue loader: activation limits, draw and reveal bindings", MobileSuYueChecks.Loader),
    ("Mobile Su Yue AI: builds, resolves active Luocai and replays", MobileSuYueChecks.Ai),
    ("Mobile Su Yue Zhudian: public piles, transfers, recasts and bonuses", MobileSuYueChecks.Zhudian),
    ("Mobile Su Yue Luocai: name and rank, three or five revealed", MobileSuYueChecks.Luocai),
    ("Mobile Su Yue damage: first injury and nine palace cards", MobileSuYueChecks.Damage),
    ("Mobile Su Yue victory: thirteen ranks win for the builder", MobileSuYueChecks.Victory),
    ("Mobile Bing Yuan Bingde: current play suit counts and repeat limits", MobileBingYuanBingdeChecks.Run),
    ("Mobile Bing Yuan loader: suit bindings and phase limits", MobileBingYuanBingdeChecks.Loader),
    ("Mobile Bing Yuan AI: legal costs, recast and choice replay", MobileBingYuanBingdeChecks.AiAndCosts),
    ("Mobile Bing Yuan Qingtao: Draw and Ending recast, bonus and skip cold", MobileBingYuanQingtaoChecks.Run),
    ("Card Fei Yao Zhenfeng: hidden hand, both directions and original card return", FeiYaoZhenfengChecks.Branches),
    ("Card Fei Yao Zhenfeng: consecutive correct answers, cap and reset cold", FeiYaoZhenfengChecks.Streak),
    ("Card Fei Yao Zhenfeng: nested Slash returns to the same Nullification cold", FeiYaoZhenfengChecks.ResponseUse),
    ("Card Fei Yao Zhenfeng: loader rejects unsafe prediction and Slash bindings", ProgramCommittedUseContractChecks.PredictionContracts),
    ("Card Fei Yao Zhenfeng: AI guesses and replays", FeiYaoZhenfengChecks.AiRoles),
    ("Card Dong Wan Jieling: printed suits, distance, debits, injury and rescue", DongWanJielingChecks.Run),
    ("Card Dong Wan Shengdu: stacking, actual draws and source removal", DongWanShengduChecks.Run),
    ("Card Dong Wan Shengdu: skip face-down turn and settle before Preparation cold", DongWanShengduChecks.Timing),
    ("Card Dong Wan Jieling: multiple targets with both outcomes", DongWanMultipleTargetChecks.Run),
    ("Card Dong Wan: reject invalid conversion and marker contracts", DongWanJielingChecks.ValidateBindings),
    ("Card Dong Wan: AI converts cards and collects a marked draw", DongWanJielingChecks.AiRoles),
    ("Card Cao An Min Xianwei: payments, deck use, fallback and attack range", CaoAnMinXianweiChecks.Run),
    ("Card Cao An Min Xianwei: external abolition, restoration and permanent relations", XianweiExternalChecks.Run),
    ("Card Cao An Min Xianwei: distinguish offensive and defensive mounts", CaoAnMinXianweiChecks.Mounts),
    ("Card Cao An Min Xianwei: whole area closure before the first turn", XianweiExternalChecks.WholeArea),
    ("Card Cao An Min Xianwei: AI chooses slot and recipient", CaoAnMinXianweiChecks.AiSelection),
    ("Card Cao An Min Xianwei: validate equipment payment and search bindings", CaoAnMinXianweiChecks.ValidateBindings),
    ("Card Bian Xi Dunxi: AI uses a marked opponent and replays", BianXiDunxiChecks.AiSelection),
    ("Card Bian Xi Dunxi: an issued mark survives source death", BianXiSourceLossChecks.Run),
    ("Card Bian Xi Dunxi: designation, stacked marks and deterministic Slash return", BianXiDunxiChecks.Run),
    ("Card Bian Xi Dunxi: delayed placement, range, duplicate and dying returns", BianXiDelayedChecks.Run),
    ("Card Bian Xi Dunxi: foreign reselection, same-target loss and rescue", BianXiTrickChecks.Run),
    ("Card Xue Ling Yun AI: black judgment, recipient and two distinct cards", XueLingYunXialeiChecks.AiDiscardChoices),
    ("Card Xue Ling Yun Xialei: private selection, pile ends, usage and reset cold", XueLingYunXialeiChecks.Run),
    ("Card Xue Ling Yun Anzhi: one or nine discard entries, exact pair and replay", XueLingYunAnzhiChecks.DiscardCountBoundaries),
    ("Card Xue Ling Yun Anzhi: judgment, turn discard selection and suppression cold", XueLingYunAnzhiChecks.Run),
    ("Card Wu Ban Youzhan: loss groups, next damage, draw limits and ending compensation cold", WuBanYouzhanChecks.Run),
    ("Card Wu Ban Youzhan: hand and equipment in one batch count once", WuBanGroupedLossChecks.Run),
    ("Card Wu Ban Youzhan: two physical cards in one response", WuBanYouzhanChecks.PairResponse),
    ("Card Wu Ban Youzhan: Xiuhao prevents a boosted Duel and preserves the next hit", WuBanPreventionChecks.Run),
    ("Card Wu Ban Youzhan: reject ambiguous loss and ending definitions", WuBanYouzhanChecks.ValidateDefinitions),
    ("Wang sisters Huguan: independent first red suit grants and turn expiry cold", WangSistersHuguanChecks.IndependentFirstRedSuitGrantsAndTurnExpiryCold),
    ("Card Wang Yue Mingluan: actual recovery, discard selection, five-card cap and cold replay", WangYueMingluanChecks.Run),
    ("Wang Tao Yaopei uses only suits absent from the other discard phase and allows zero discards", WangTaoYaopeiChecks.PaysAnAbsentSuitAndHandlesAnEmptyDiscardPhase),
    ("Shi Guo Yuan Elite Xiugeng: record caps, three-card deficit and equal hands cold", EliteShiGuoYuanChecks.RecordCapsDeficitAndEqualHandsCold),
    ("Shi Guo Yuan: elite Chenshe matches suit or color and spends its one attempt cold", EliteShiGuoYuanChensheChecks.SuitColorAndLimitedAttemptCold),
    ("Shi Guo Yuan: frozen comparison permanent limit and latest record cold", ShiGuoYuanChecks.FrozenComparisonPersistentLimitAndLatestRecordCold),
    ("Shi Xin Xian Ying: own private view atomic discard suit quota and self Qingshi cold", ShiXinXianYingChecks.OwnPrivateViewAtomicDiscardSuitQuotaAndSelfQingshiCold),
    ("Elite Shi Xin Xian Ying: third unique leader and tie cold", ShiXinXianYingChecks.EliteJiejieThirdUniqueLeaderAndTieCold),
    ("Shi Huan Jie: atomic exchange paid source loss derived skills and turn expiry cold", ShiHuanJieChecks.AtomicHandExchangePaidSourceLossDerivedSkillsAndActualTurnExpiryCold),
    ("Card Overseas Shi Huan Jie: Gongmou exchanges exact hands and grants only Qice cold", ShiHuanJieChecks.OverseasGongmouExchangesHandsAndGrantsOnlyQiceCold),
    ("Card Overseas Shi Cao Zhen: Sifeng uses native suit and settles private queue cold", CardOverseasShiCaoZhenChecks.SifengUsesNativeSuitAndSettlesPrivateQueueCold),
    ("Mobile Shi Tai Shi Ci: Hanzhan completes one native Sifeng use cold", CardOverseasShiCaoZhenChecks.MobileHanzhanCompletesOneSifengUseCold),
    ("Shi Zhao Yun: lifetime hand names, shared round zero quota, unlimited basics and fixed-four cold recovery", ShiZhaoYunChecks.LifetimeHandNamesCardlessRoundQuotaUnlimitedBasicsAndFixedFourCold),
    ("Shi Yu Ji: Fuji marked Slash Duel response and empower expiry", MobileShiYuJiChecks.FujiMarkedSlashDuelResponseAndEmpowerExpiry),
    ("Card overseas Shi Yu Ji: Fuji draws two and keeps issued action cold", CardOverseasShiYuJiChecks.FujiDrawsTwoForTiedFewestAndKeepsIssuedActionCold),
    ("Shi Lu Su: real foreign hand use two refills conversion and next-turn expiry cold", ShiLuSuChecks.ActualForeignHandUseTwoRefillsAndNextTurnExpiryCold),
    ("Shi Lu Su Elite III: first two native borrowed-hand refills reach four cold", ShiLuSuChecks.EliteIiiRefillsToFourForTheFirstTwoNativeUsesCold),
    ("Shi Lu Su Elite II: current HP gates grants and the first two refills reach four cold", ShiLuSuChecks.EliteIiChecksCurrentHpOnlyWhenSharingCold),
    ("Shi Lu Su early Haoshi: use current max HP and versioned refill limits cold", ShiLuSuChecks.EarlyHaoshiUsesMaxHpAndVersionedRefillLimitsCold),
    ("Shi Lu Su early Dimeng: separate pair limit from lost HP cold", ShiLuSuChecks.EarlyDimengSeparatesPairLimitAndLostHpCold),
    ("Shi Lu Su Dimeng: original lesser hand receives the native draw cold", ShiLuSuChecks.DimengDrawUsesTheOriginalLesserHandRecipientCold),
    ("Anniversary Qingren: one actual Yizan Use returns the original native Draw cold", AnniversaryQingrenDrawChecks.OneYizanUseReturnsOriginalQingrenDrawCold),
    ("Shi He Qi: issued global Yingji cleanup uses physical move after source loss cold", ShiHeQiChecks.IssuedGlobalYingjiCleanupUsesPhysicalMoveAfterSourceLossCold),
    ("OL He Qi Shanxi: Armor bone leaves four reveal slots cold", OlHeQiShanxiBoneChecks.ShanxiCountsTheActualOccupiedArmorBoneCold),
    ("OL He Qi Shanxi: obtains a concealed Peach bone cold", OlHeQiShanxiBoneChecks.ShanxiObtainsConcealedPeachBoneCold),
    ("OL He Qi Shanxi: actual Gujing redirected gain returns cold", OlHeQiShanxiBoneChecks.ShanxiResumesActualGujingRedirectedGainCold),
    ("OL He Qi Shanxi: Gujing retains original hand equipment cold", OlHeQiShanxiBoneChecks.ShanxiRetainsGujingSourceHandEquipmentCold),
    ("Mobile Shi He Qi Yingji: earlier ending child cannot cancel the remaining global cleanup cold", MobileShiHeQiYingjiCleanupOwnerChecks.EarlierEndingChildRemovingFirstMarkDoesNotCancelGlobalCleanupCold),
    ("Mobile Shi Tian Feng Sijian issued debt survives suppression", MobileShiTianFengSijianIssuedDebtChecks.IssuedSijianDebtSettlesOnTheOriginalNextUseWhileSourceIsSuppressedCold),
    ("Mobile Shi Tian Feng Sijian native Nullification pays issued debt", MobileShiTianFengSijianIssuedDebtChecks.IssuedSijianDebtReturnsThroughOriginalPhysicalNullificationCold),
    ("Shi Zhou Yu Chiyun: first gain is independent in inserted Play cold", MobileShiZhouYuChiyunPhaseChecks.FirstGainIsIndependentInInsertedPlayCold),
    ("OL Huang Cheng Yan Yinshi: colorless paid Zhangba Slash is prevented cold", OlHuangChengYanYinshiCardColorChecks.ProtectsAgainstColorlessPaidZhangbaSlashCold),
    ("Anniversary Xiahou Hui Jikun requires an actual obtainable pair", AnniversaryXiahouHuiJikunCandidateChecks.FifthLossRequiresAnObtainablePairAndTenthLossCanPayCold),
    ("Shi Sun Chen: different suits private simultaneous gifts and damage quota cold", ShiSunChenChecks.DistinctCostPrivateCommitmentsNativeGiftsAndDamageQuotaCold),
    ("Card Overseas Shi Sun Chen: Nigu settles private gifts without a damage quota", ShiSunChenChecks.OverseasNiguKeepsPrivateGiftsWithoutDamageCharges),
    ("Shi Xiao Qiao: exact copy source preserves independent instance and state", ShiXiaoQiaoChecks.ExactCopySourcePreservesIndependentInstanceAndState),
    ("Shi Deng Ai: full capacity entity losses threshold rewards and paid cold", ShiDengAiChecks.FullCapacityPerEntityLossAndThresholdSpendPaidChildCold),
    ("Card Overseas Shi Deng Ai: exact two five and seven charge rewards cold", ShiDengAiChecks.OverseasSpendsAtTwoFiveAndSevenCold),
    ("Peak Doudizhu Shi Deng Ai: exact discard rewards then ordinary recipient draws cold", ShiDengAiChecks.PeakAutomaticDiscardRewardsThenTwoOrdinaryDrawsCold),
    ("Card Overseas Shi Sun Jun: native damage pays armed edition quota cold", CardOverseasShiSunJunChecks.RealDamagePaysEachEditionAndWidensPhaseLimitCold),
    ("Test Shi Sun Jun: Xiongtu retains its single phase use cold", CardOverseasShiSunJunChecks.TestServerXiongtuKeepsOneUsePerPhaseCold),
    ("Card Overseas Shi Chen Dao: real damage adjusts Yi and frozen preparation draws cold", CardOverseasShiChenDaoChecks.RealDamageAndFrozenPreparationDrawCold),
    ("Shi Sun Chen Lulian: Duel draw and momentum return cold", ShiSunChenChecks.LulianDuelDrawAndMomentumReturnCold),
    ("Card Overseas Shi Sun Chen: Lulian can target either tied minimum including self", ShiSunChenChecks.OverseasLulianCanChooseEitherTiedMinimumIncludingSelf),
    ("Shi Xiao Qiao Heyun: self-loss retains original two-card draw cold", ShiXiaoQiaoChecks.HeyunSelfLossRetainsOriginalTwoCardDrawCold),
    ("OL Fan Jiang Zhang Da Juesheng: original recipient skill grant returns cold", FanJiangZhangDaChecks.JueshengReturnsOriginalRecipientSkillGrantCold),
    ("Shi Wei Yan: paid phase quotas Yinzhan mission and backwater cold", ShiWeiYanChecks.PaidPhaseQuotasYinzhanMissionAndBackwaterCold),
    ("Shi Wei Yan: dying mission failure keeps paid parent and Kunfen cold", ShiWeiYanChecks.DyingMissionFailureKeepsPaidParentAndKunfenCold),
    ("Shi Wang Chang: hidden top deck exact use turn and round name limits cold", ShiWangChangChecks.ShepanHiddenTopDeckExactUseTurnAndRoundNameLimitsCold),
    ("Shi Wang Chang Kaiji: ordered recipients and single reward cold", ShiWangChangChecks.KaijiOrderedRecipientsAndSingleRewardCold),
    ("Actor top-deck: one opaque hand or three-zone choice only", ActorTopDeckProgramChecks.OnlyAcceptsUnfilteredSingleActorCard),
    ("Shi Wang Chang Elite I Shepan: non-damage trick mixed zones and equal hands cold", EliteOneShiWangChangChecks.NonDamageTrickMixedZonesAndEqualHandsCold),
    ("Shi Wang Chang Elite I Shepan: handless source judgment and delayed exclusion cold", EliteOneShiWangChangChecks.HandlessSourceJudgmentAndDelayedExclusionCold),
    ("Shi Wang Chang Elite III Kaiji: diamond reward and no minimum cold", EliteShiWangChangChecks.ThirdTestKaijiQualifiesOnlyDiamondCold),
    ("Anniversary Liu Yong Fengxiang: Xi leader change and damage draw use original receipt cold", AnniversaryLiuYongFengxiangChecks.XiLeaderChangeAndDamageDrawUseOriginalReceiptCold),
    ("Mou Guan Ping Wuwei: whole-color Slash options and repeated native Draw cold", MouGuanPingChecks.WholeColorSlashOptionsAndRepeatedNativeDrawCold),
    ("OL Lu Shi Zhuyan: opening hand cap and actual Ending recovery cold", OlLuShiZhuyanDrawChecks.OpeningHandCapAndActualEndingRecoveryCold),
    ("Mou Cao Ang Fengmin: foreign equipment loss draws for empty slots once cold", MouCaoAngAnniversaryChecks.ForeignEquipmentLossDrawsForEmptySlotsOnceCold),
    ("Mou Cao Ang Fengmin: remaining Armor bone leaves four draws cold", MouCaoAngFengminBoneChecks.FengminCountsRemainingArmorBoneCold),
    ("Happy Shuangshu: inserted and natural Draw each open their native attempt cold", HappyShuangshuNativeDrawChecks.InsertedAndNaturalDrawEachOpenTheirNativeAttemptCold),
    ("Happy Shuangshu: draw observers preserve inserted and natural physical cards cold", HappyShuangshuNativeDrawChecks.DrawObserversPreserveInsertedAndNaturalPhysicalCardsCold),
    ("Happy Shuangshu: paid Draw gains return before each DrawEnded cold", HappyShuangshuNativeDrawChecks.PhysicalDrawGainsReturnBeforeEachDrawEndedCold),
    ("OL Du Fu Ren Shunshi: paid off-turn gift funds the first unskipped Draw cold", OlDuFuRenShunshiDrawBoundaryChecks.OffTurnGiftFundsFirstUnskippedDrawCold),
    ("OL Zhang Shi Ping Hongji: foreign promise returns through second native Draw cold", OlZhangShiPingHongjiNativeDrawChecks.ForeignPromiseReturnsThroughSecondNativeDrawCold),
    ("OL Zhang Shi Ping Hongji: foreign promise returns through light Draw cold", OlZhangShiPingHongjiNativeDrawChecks.ForeignPromiseReturnsThroughLightDrawCold),
    ("OL Zhang Shi Ping Xinggu: replaces the concealed defensive mount bone cold", OlZhangShiPingXingguBoneChecks.XingguReplacesBoneInActualMountSlotCold),
    ("Classic Sidi: original Play restriction expires in Hongji's extra Play cold", ClassicSidiActualPlayChecks.SidiEndsWithOriginalPlayBeforeHongjiPlayCold),
    ("OL Huang Chengyan Jiezhen: two actual Plays restore both targets next turn cold", OlHuangChengYanJiezhenChecks.TwoActualPlaysRestoreBothConversionsNextTurnCold),
    ("Mobile Shen Zhuge Liang Qixing: initial and both actual Draw ends exchange original stars cold", MobileShenZhugeLiangQixingDrawEndChecks.InitialAndBothActualDrawEndsExchangeOriginalStarsCold),
    ("OL Zhang Ji Lueming: Zhenyi effective rank returns to original Lueming cold", ZhangJiChecks.ZhenyiEffectiveRankReturnsToOriginalLuemingCold),
    ("Shi Chen Zhi: paid HE extra turn lease and dying recovery cold", ShiChenZhiChecks.ExtraTurnDiscardChildrenDyingRecoveryAndSameRoundLimitCold),
    ("Multiplayer: human seats prompts privacy and cold replay", MultiplayerChecks.MultipleHumansWaitRespondAndReplay),
    ("LAN rooms: HTTP players AI isolation retries and match completion", LanRoomChecks.HttpPlayersAiAndIsolation),
    ("Bagua response: failed judgment hand Dodge and cold replay", BaguaResponseChecks.FailedJudgmentReturnsToDodgeAndColdReplay),
    ("Wushuang mode: native shop growth acquired skills replacement and replay", WushuangModeChecks.NativeShopGrowthAcquiredSkillsReplacementAndReplay),
    ("Wushuang mode: explicit clock expires paid child and cold replay", WushuangModeChecks.ExplicitClockExpiresPaidChildAndColdReplay),
    ("Wushuang mode: destroyed equipment Nullification and delayed placement cold", WushuangModeChecks.PurchasedEquipmentNullificationAndDelayedPlacementKeepExactDestroyedPaymentCold),
    ("Wushuang AI shop: emergency opening and hand synergy", WushuangAiShopChecks.EmergencyOpeningAndHandSynergyUseExecutableBenefits),
    ("Wushuang AI shop: native multiple purchases and paid child cold", WushuangAiShopChecks.NativeAiMultiplePurchasesResumeThePaidAcquisitionParentCold),
    ("Wushuang AI combat: thorns self defeat and lethal cold", WushuangAiCombatChecks.ThornsAvoidsSelfDefeatButDoesNotInventRetaliationAfterDeathCold),
    ("Wushuang AI combat: nullified trick claims once finished physical card cold", WushuangAiCombatChecks.NullifiedTrickClaimsItsOnceFinishedPhysicalMaterialCold),
    ("Wushuang tactic regression: exempt hand limit skips manual and automatic discard", WushuangModeChecks.HandLimitExemptTacticsSkipBothManualAndAutomaticDiscard),
    ("Wushuang combat: NoArmorFixedDamageAndFiniteReduction", WushuangCombatChecks.NoArmorFixedDamageAndFiniteReduction),
    ("Wushuang combat: DrawTwoAndAdditionalDismantlementKeepNativePaymentsCold", WushuangCombatChecks.DrawTwoAndAdditionalDismantlementKeepNativePaymentsCold),
    ("Wushuang combat: RecastAndActualDrawThresholdResumeTheirPaidInstruction", WushuangCombatChecks.RecastAndActualDrawThresholdResumeTheirPaidInstruction),
    ("Wushuang combat: LightningJudgmentsUseNativeReplacementAndSourcelessDamage", WushuangCombatChecks.LightningJudgmentsUseNativeReplacementAndSourcelessDamage),
    ("Wushuang combat: DyingExitDamageWaitsForItsNativePaidChildCold", WushuangCombatChecks.DyingExitDamageWaitsForItsNativePaidChildCold),
    ("Wushuang combat: native draw threshold damage preserves suspended before-damage cold", WushuangCombatChecks.NativeDrawThresholdDamageKeepsSuspendedBeforeDamageCold),
    ("Wushuang combat: finalized damage response judgment keeps exact materials cold", WushuangCombatChecks.FinalizedDamageResponseJudgmentReplacesItsOwnMaterialCold),
    ("Wushuang combat: paid Tianming native Draw2 keeps original Slash cold", WushuangCombatChecks.ActualTargetPaidTianmingDrawThresholdReturnsOriginalSlashCold),
    ("Wushuang audit combat: JieyingClaimsOnlyAfterNativeTurnEndedAndResumesGainChildCold", WushuangAuditCombatChecks.JieyingClaimsOnlyAfterNativeTurnEndedAndResumesGainChildCold),
    ("Guandu mode: frozen roster private rotating draft tier five military deck", GuanduModeChecks.RealPackageFreezesRosterRotatesPrivateDraftAndDealsTierFiveMilitaryDeck),
    ("Guandu mode: scoped options and historical checkpoint shape", GuanduModeChecks.GuanduOptionsRemainScopedAndOldCheckpointShapeStaysUnchanged),
    ("Guandu mode: enemy hand friendly penalty and native commander victory", GuanduModeChecks.NativeKillsTransferEnemyHandPunishFriendlyKillsAndDeferCommanderVictory),
    ("Guandu mode: real deck exhaustion finishes native draw children", GuanduModeChecks.ActualDeckExhaustionWaitsForDrawChildrenAndAwardsAiArmy),
    ("Guandu 2026: fixed-seed all-AI match and command replay", Guandu2026ModeChecks.FixedSeedAllAiMatchAndCommandReplay),
    ("Guandu 2026: Hold the Line applies per accepted conversion in the actual turn", Guandu2026RuleChecks.HoldTheLineUsesEachAcceptedConversionWithinItsActualTurn),
    ("Guandu 2026: friendly kill discards hand and keeps equipment", Guandu2026RuleChecks.FriendlyKillDiscardsHandAndKeepsEquipment),
    ("Clan Xun Chen: first trick orders original card and private exchange", ClanXunChenChecks.FirstTrickOrdersOriginalCardAndPrivateExchange),
    ("Mou Tian Feng: recipient self-defense can renew the original gift", MouTianFengAdviceChecks.RecipientSelfDefenseCanRenewWithinOriginalTurn),
    ("Mou Tian Feng: virtual Duel returns once to completed Slash cold", MouTianFengXiaojieChecks.VirtualDuelReturnsOnceToCompletedSlashCold),
    ("Guandu events: counterspell Use and played Slash keep distinct global count", GuanduEventChecks.TenthUseCountsNativeCounterspellButNotPlayedSlash),
    ("Guandu events: tenth global use native replay and target legality", GuanduEventChecks.TenthUsesGlobalNativeCounterAndRevalidatesOriginalTarget),
    ("Guandu events: tenth BorrowedSword preserves owner and paired source victim", GuanduEventChecks.TenthBorrowedSwordRechecksOnlyWeaponOwnersAndKeepsThePairedSourceVictim),
    ("Guandu events: real turn start duel or health loss and cold resume", GuanduEventChecks.TurnStartDuelAndHpLossRetainRealSourceAndCold),
    ("Guandu events: hold line round allowance next discard debt extra turn", GuanduEventChecks.HoldLineTracksRoundDebtAcrossGenuineExtraTurn),
    ("Guandu chariot: Wusheng response destroyed invoice and cold native completion", GuanduChariotChecks.RedChariotWushengResponseKeepsSingleDestroyedInvoiceAndTypedCompletion),
    ("Guandu Borrowed Sword: native fallback destroys chariot without transfer cold", GuanduChariotChecks.BorrowedSwordFallbackDestroysChariotWithoutTransferCold),
    ("Anniversary Du Kui Peiqi: filters chariot and repeats only after actual delivery cold", GuanduChariotChecks.PeiqiMovesOnlySurvivingEquipmentCold),
    ("Anniversary Du Kui Peiqi: reoffers the concealed Gujing bone after actual delivery cold", PeiqiBoneChecks.PeiqiMovesAndReoffersOtherOwnersBoneCold),
    ("Mobile Shi Yang Hong Yuanmo: filters chariot and moves actual Bagua cold", GuanduChariotChecks.YuanmoMovesOnlySurvivingEquipmentCold),
    ("Mobile Shi Yang Hong Yuanmo: actual weapon range loss draws for donor cold", GuanduChariotChecks.YuanmoDrawsForRealRangeLossCold),
    ("Elite I Shi Yang Hong Yuanmo: all lost attack coverage draws for its original holder cold", EliteShiYangHongChecks.FirstTestYuanmoDrawsAllLostCoverageCold),
    ("Mobile Shi Yang Hong Yuanmo: delivers concealed Gujing bone without range draw cold", YuanmoBoneChecks.YuanmoMovesOtherOwnersBoneWithoutDrawCold),
    ("Mobile Mou Tian Yu Zhenxi: filters chariot and resumes original Slash cold", GuanduChariotChecks.ZhenxiOffersOnlySurvivingFieldMovesCold),
    ("Mobile Mou Tian Yu Zhenxi: relocates another source's concealed bone and resumes Slash cold", ZhenxiBoneChecks.ZhenxiRelocatesOtherOwnersBoneAndResumesSlashCold),
    ("Guandu cards: recovery chains and exact recast", GuanduCardChecks.ReinforcementsAndUnitedEffortKeepNativeRecoveryChainsAndRecast),
    ("Guandu generals: foreign normal draw interception and exact payment cold", GuanduGeneralChecks.JieliangPaysBeforeForeignNormalDrawAndUsesActualTurnHandLimit),
    ("Guandu generals: Xiying exact turn paid refusal blocks use and response", GuanduGeneralChecks.XiyingPaidRefusalBlocksTrueUseAndResponseForOnlyTheActualTurn),
    ("Dragon boat activity: opt in team only fixed draft and cold restore", DragonBoatGeneralChecks.ActualPackageDraftIsOptInAndSharedWithOnlyTheTeammate),
    ("Dragon boat activity: treasure cap friendly damage loss and extra turn boundary", DragonBoatGeneralChecks.TreasurePaymentsCapAndTwoActualRoundsIncludeExtraTurns),
    ("Dragon boat generals: actual damage points and exact Jianji card cold", DragonBoatGeneralChecks.DianhuCountsRealDamagePointsAndJianjiKeepsItsNativeExactCard),
    ("OL Huang Quan Dianhu: marked Silver Lion recovery offers original Draw1 replacement cold", OlHuangQuanDianhuDrawReplacementChecks.SilverLionRecoveryOffersOriginalOwnerZenrunReplacementCold),
    ("OL Huang Quan Jianji: recipient's native Draw1 replacement grants no exact-card use cold", OlHuangQuanJianjiDrawReplacementChecks.RecipientMayReplaceDrawWithoutUseRightForObtainedCardCold),
    ("Wenhe activity: real eight seats private draft and cold restore", WenhePackageChecks.RealOptInOfficialRosterPrivateDraftAndColdRestore),
    ("Wenhe mode grants: native suppression death curse and cold rules", WenheRuleGrantChecks.NativeSuppressionAndDeathCursePreserveModeRulesNirvanaAndChampionMark),
    ("Wenhe rules: first round all actors nearest Slash and cold prompt", WenheRuleChecks.FirstRoundChaosIncludesOwnerUsesNearestPhysicalSlashAndColdPrompt),
    ("Wenhe rules: native death children reward then sole survivor", WenheRuleChecks.KillRewardRaisesOnlyMaximumDrawsThreeAndFinalDeathChildPrecedesWinner),
    ("Wenhe rounds: famine host dies without issuing the rule twice", WenheRoundRuleChecks.FamineIssuesOnceWhenItsHostActuallyDiesAtOldRoundEnd),
    ("Wenhe rounds: equipment replacement finishes children before next tied actor", WenheRoundRuleChecks.EquipmentReplacementCompletesOneParticipantChildBeforeTheNextTie),
    ("Wenhe rounds: last stand rescue draw and extra turn paid once", WenheRoundRuleChecks.LastStandRescueDrawAndExtraActualTurnArePaidOnceEach),
    ("Wenhe rounds: sweep source damage chain propagation and ordinary loss", WenheRoundRuleChecks.SweepAddsAtTheSourceOnceWhileChainAndHpLossStayExact),
    ("Wenhe rounds: all dead famine waits for frozen children before draw", WenheRoundRuleChecks.FamineAllDeadCompletesAsDrawAfterItsFrozenDeathChildren),
    ("Wenhe poison: serial public loss hidden transfers and cold return", WenhePoisonChecks.PublicDeparturesAreSerialNativeLossesAndHiddenTransfersStayOpaque),
    ("Wenhe poison: physical conversion pays loss before Slash and dying", WenhePoisonChecks.ConvertedPhysicalPoisonPaysBeforeItsRealSlashAndCanEnterDying),
    ("Wenhe poison: fire attack waits for public poison cost before damage", WenhePoisonChecks.FireAttackWaitsForItsPublicPoisonCostBeforeDamage),
    ("Hell activity: five tiers dormant auxiliary private draft checkpoint", HellActivityChecks.RealPackageFiveTiersDormantAuxiliaryRotatedDraftAndCheckpoint),
    ("Hell activity: four stages await deaths and unlock hidden boss", HellActivityChecks.FourStagesWaitForDeathChildrenAndRealMengpoUnlocksHiddenBoss),
    ("Hell activity: living Mengpo keeps ordinary final boss and victory", HellActivityChecks.LivingMengpoDoesNotUnlockHiddenBossOrBlockFinalVictory),
    ("Hell ordinary tricks: Qice permission preserves other names and materials", HellOrdinaryTrickChecks.QicePermissionFilterKeepsOtherNamesAndUnpaidMaterials),
    ("Hell tier: Chongsheng keeps owned zones limited ledger and cold draw", HellTierPrivilegeChecks.ChongshengPreservesHandEquipmentAndLimitedLedgerAcrossColdDraw),
    ("Hell Dizang: abolished mounts native recast draw cold", HellDizangChecks.AbolishedMountSlotsNativeRecastPaymentDrawAndCold),
    ("Hell Mengpo: exact lost skill restoration native soul card", HellMengpoChecks.WanghunRestoresOnlyItsOwnSkillsAndDestroysSoulWithColdChildren),
    ("Shanhe campaign: frozen content routes and nested views", ShanheCampaignChecks.ContentRoutesAndPublishedNestedListsAreFrozen),
    ("Shanhe exit: map choice battle reward and cold journal", ShanheCampaignChecks.EndExpeditionFromMapChoiceBattleAndRewardReplaysCold),
    ("Shanhe economy: skills category surcharge actual payments and cold", ShanheCampaignChecks.SkillShopEscalationUsesActualPaymentAndResetsAtNextShopCold),
    ("Shanhe economy: native victory interest bargain recycling and five refreshes cold", ShanheCampaignChecks.EconomyVictoryInterestDiscountRefundAndFiveRefreshesUseRealCommandsCold),
    ("Shanhe reward economy: grouped non tactic declines preserve pending groups cold", ShanheCampaignChecks.GroupedNonTacticDeclinesResolveOnlyTheirGroupAndReplayCold),
    ("Shanhe reward economy: signed income ordinary and boss bases once cold", ShanheCampaignChecks.SignedIncomeModifiersApplyToOrdinaryAndBossBasesOnceCold),
    ("Shanhe incoming reduction: zeroed segments round quota and reset", ShanheIncomingReductionChecks.RoundBudgetCountsZeroedSegmentsAndResetsAfterThree),
    ("Shanhe incoming reduction: elemental chain independent recipient budgets", ShanheIncomingReductionChecks.ElementalChainRecipientsReduceWithIndependentOwnerBudgets),
    ("Shanhe opening boss stage: native opening damage preserves unfinished startup", ShanheBossOpeningStageChecks.RealOpeningDrawDamageTransformsWithoutRetiringTheUnfinishedStartup),
    ("Shanhe opening boss stage: actual turn interruption still starts the boss turn", ShanheBossOpeningStageChecks.ActualTurnLethalStillRetiresThatTurnAndStartsTheBossNaturalTurn),
    ("Shanhe hand limit stock: paid exemptions preserve partial discard", ShanheHandLimitStockChecks.PaidExemptionsRefreshTheSamePartlyPaidDiscard),
    ("Shanhe persistent market: chapter shelf survives ordinary map choices", ShanhePersistentMarketChecks.ChapterShelfSurvivesMapChoicesAndOnlyResetsAcrossChapters),
    ("Shanhe persistent market: frozen battle seed isolated wallet and health quotes", ShanhePersistentMarketChecks.BattleMarketStartsFromFrozenStateWithoutCampaignHistoryOrDoublePayment),
    ("Shanhe live market: paid skills tactics cards and original play prompt", ShanheLiveMarketChecks.PaidSkillTacticAndCardsApplyNowAndKeepTheOriginalPrompt),
    ("Shanhe live market: purchased card joins the suspended Slash response", ShanheLiveMarketChecks.ACardBoughtDuringSlashResponseJoinsThatExactResponse),
    ("Shanhe live market: negative health purchases keep the original dying", ShanheLiveMarketChecks.DyingPurchasesUseRealNegativeHealthAndReturnTheOriginalRescue),
    ("Native draw threshold: mandatory owner hand gain definition", NativeDrawThresholdDefinitionChecks.ThresholdRequiresMandatoryOwnerHandGainAndPositiveCount),
    ("Shanhe draw threshold: Niepan dying draw returns to original damage", ShanheDrawThresholdChecks.NiepanDyingDrawCrossesOneThresholdAndResumesOriginalDamage),
    ("Bound group recast: owner material counts zones and old single window", BoundCardsRecastDefinitionChecks.GroupsRequireOneOrTwoOwnedHeMaterialsAndKeepSingleCardWindow),
    ("Applied damage reflection: owner segment definition contract", AppliedDamageReflectionDefinitionChecks.ReflectionRequiresAnOwnerAppliedSegmentAndUnconditionalEffect),
    ("Shanhe applied damage reflection: separate real segments and outside-turn qualification", ShanheAppliedDamageReflectionChecks.OutOfTurnAppliedSegmentsReflectWithoutAggregatingHpLossOrSmallDamage),
    ("Deck card gain: native filter shortfall and movement child return", DeckCardGainChecks.NativePileSelectionShortfallAndGainChildReturnKeepOneReceipt),
    ("Shanhe boss stages: paid lethal Slash transitions and second form cold", ShanheBossStageChecks.LethalSlashRetiresPaidMaterialAndSecondFormCold),
    ("Shanhe boss stages: own-turn retaliation retires original turn cold", ShanheBossStageChecks.BossTurnRetaliationRetiresOriginalTurnCold),
    ("Shanhe boss stages: native zero maximum transforms before direct death cold", ShanheBossStageChecks.ZeroMaximumNativeReplacementStillTransformsCold),
    ("Program capped refill: loader shape hashes and public AI", ProgramCappedRefillChecks.LoaderAndPublicAiHonorFixedCappedRefillGoals),
    ("Program capped refill: native target cap excess hand and existing goals", ProgramCappedRefillChecks.NativeRefillCapsCurrentMaxHpAndPreservesExcessHands),
    ("Shanhe Niepan skill stock: bought self-dying rescue resumes lethal parent", ShanheNiepanSkillStockChecks.PurchasedNiepanClearsRealOwnedCardsAndResumesLethalDamageParentAlive),
    ("Shanhe shop refresh: free quota stacks before independent paid allowance", ShanheShopRefreshChecks.FreeRefreshesStackBeforeMembershipPaidAllowanceAndNeedNoCopper),
    ("Shanhe unlimited refresh: resource school completion and twenty-five paid uses", ShanheUnlimitedRefreshChecks.CompletingResourceSchoolUnlocksMoreThanTwentyPaidRefreshes),
    ("Shanhe unlimited refresh: free priority finite membership and wallet", ShanheUnlimitedRefreshChecks.UnlimitedRefreshesKeepFreePriorityAndFiniteMembershipBoundaries),
    ("Shanhe shop restock: perk purchase skill replacement and unique stock", ShanheShopRestockChecks.BuyingRestockAndReplacingSkillsAreAtomicAndHonorUniqueStock),
    ("Shanhe shop quality: actual twenty percent frozen quotes rejected queries", ShanheShopQualityChecks.ActualTwentyPercentSourcesKeepFixedSuccessFailureQuotesAndRejectedQueriesPure),
    ("Shanhe shop quality: balanced white exclusion Wolong schools and market migration", ShanheShopQualityChecks.BalancedWhiteExclusionWolongSchoolsAndMarketMigration),
    ("Shanhe Qianlong: paid live skills replacement slots and Slash ledger", ShanheQianlongChecks.LivePurchasesReplacementAndUnlockedSlotsRecomputeWithoutResettingPaidSlashes),
    ("Shanhe allied tricks: ordinary identity keeps hidden roles private", ShanheAlliedTrickChecks.OrdinaryIdentityDoesNotInferAlliesFromHiddenRolesOrSharedFaction),
    ("Shanhe target visibility: paid opaque slots exact entities and visible AI", ShanheTargetHandVisibilityChecks.PaidVisibilityRefreshesIssuedOpaqueSlotsAndSelectsTheExactPhysicalCard),
    ("Shanhe gambler: paid ranges deterministic income and pure quotes", ShanheGamblerChecks.PaidRangesKeepOneDeterministicIncomeAndLeaveQueriesPure),
    ("Shanhe counterspell claim: converted materials and ordinary mode isolation", ShanheCounterspellClaimChecks.MultiMaterialConversionClaimsEveryOriginalAndOrdinaryModeStaysIsolated),
    ("Shanhe armor break: double armor overflow priority and sourceless", ShanheArmorBreakTacticChecks.DoubleArmorPreservesNativeOverflowAndBypassPriorityAndSourcelessPayment),
    ("Shanhe Woxin: nested outside-turn reflections consume distinct credits", ShanheWoxinChecks.ReflectionsConsumeNewCreditsWithinTheOriginalOutsideTurn),
    ("Shanhe market: random stock category prices refresh and cold replay", ShanheMarketChecks.RandomStockCategoryPricesRefreshAndColdReplay),
    ("Shanhe special equipment: living target Set captured count and loader bounds", ShanheSpecialEquipmentChecks.OtherLivingTargetSetUsesCapturedCountAndRejectsWrongDefinitions),
    ("Shanhe inheritance: frozen initial rare skill once and cold replay", ShanheOpeningSkillChecks.InitialThreeChoiceSkillIsFrozenUnlockedOnceAndColdReplayed),
    ("Shanhe inheritance: verified rare pool and old definition fingerprints", ShanheOpeningSkillChecks.VerifiedRareCatalogAndOldDefinitionFingerprintsRemainValid),
    ("Shanhe market: insufficient funds small pools and legacy fixed stock", ShanheMarketChecks.InsufficientFundsSmallPoolsAndLegacyFixedStock),
    ("Shanhe roster: frozen pools current defaults and forged pool rejection", ShanhePlayerRosterChecks.SavedRostersFreezeLegacyCompatibilityAndRejectForgedPools),
    ("Shanhe campaign: story shop skill replacement atomic cold journal", ShanheCampaignChecks.StoryShopSkillReplacementAndColdJournalStayAtomic),
    ("Shanhe campaign: real completed battles gate rewards and full story replay", ShanheCampaignChecks.RealCompletedBattlesGateRewardsAndReplayTheWholeStory),
    ("Shanhe campaign: seeded entry encounter and content fingerprint", ShanheCampaignChecks.SeededEntryEncounterAndContentFingerprintRemainStable),
    ("Shanhe campaign: retry shuffle resources and earlier victory rejection cold", ShanheCampaignChecks.RetriedEncountersIssueNewShuffleAndRejectEarlierVictoriesCold),
    ("Shanhe opening: automatic roster private rerolls retain fixed resources cold", ShanheCampaignChecks.NoninteractiveOpeningRerollsKeepFixedResourcesCold),
    ("Shanhe rewards: balanced future rewards migration and legacy cold replay", ShanheBalancedJourneyMigrationChecks.FutureRewardsUpgradeAtSafeBoundaryAndReplayOldChoices),
    ("Shanhe Chilian: chained damage Jieming storage Liangyin frozen cursor cold", ShanheChilianCompanionChecks.ChainedDamageJiemingStorageAndLiangyinRetainFrozenCursorCold),
    ("Shanhe companion: equipped opening native roster preview and cold replay", ShanheCompanionChecks.EquippedOpeningCompanionNativeRosterPreviewAndColdReplay),
    ("Huang Zhong Tianchong forward: armored native Slash Fengshang dying entry and return", AnniversaryHuangZhongTianchongChecks.ArmoredNativeSlashSecondBodyTianchongReturnsThroughFengshang),
    ("Shanhe Manzhu AI: last HP range and converted Duel boundaries", ShanheManzhuAiChecks.AiPreservesLastHpRangeAndConvertedDuelBoundaries),
    ("Native draw threshold: native operation draw returns committed card cold", ShanheXiashengChecks.NativeDrawThresholdReturnsToCommittedCardCold),
    ("Shanhe Mulu: four followers scoped revival state children and cold", ShanheMuluChecks.FourFollowersReviveOnlyDeadSummonerElephantsWithStateChildCold),
    ("Shanhe source runtime: preview armor damage conditional registry and cold", ShanheSourceDifficultyRuntimeChecks.FrozenPreviewActualArmorDamageAndConditionalBossRegistryCold),
    ("Shanhe mobilization: dead allies revive at true new rounds and act naturally", ShanheMobilizationChecks.DeadAlliesReviveAtRealNewRoundAndRetainNaturalTurnsWithoutCards),
    ("Shanhe source campaign: three chapters native stages city receipts and cold", ShanheSource2026Checks.ThreeSourceChaptersNativeStagesCityReceiptsAndColdRecovery),
    ("Shanhe chapter mainline: six steps market gate optional battles and cold", ShanheCampaignChecks.SixMainlineStepsGateMarketAndLeaveOptionalBattlesSkippableCold),
    ("Shanhe daily travel: market upgrade reconciles frozen rewards cold", ShanheCampaignChecks.MarketTravelUpgradeExhaustsFrozenRewardsWithoutBlockingTheRouteCold),
    ("Shanhe guide tasks: typed source evidence bounded progress and cold", ShanheGuideTaskProgressChecks.TypedSourceEvidenceAccumulatesWithoutLocalDifficultyOrDuplicateCredit),
    ("Shanhe campaign: repeated acquisition identities hashes boss groups and all instances cold", ShanheRepeatableTacticChecks.CampaignRepeatedAcquisitionsRespectIdentityHashAndKeepAllInstancesCold),
    ("Shanhe campaign: decline frozen rewards exact gold once and cold journal", ShanheCampaignChecks.DecliningPublishedRewardsPaysOnceAndReplaysWithoutReroll),
    ("Shanhe codex: initial tactics frozen grants validation and cold replay", ShanheCodexLoadoutChecks.InitialTacticsValidateFreezeGrantAndReplayWithoutChangingContent),
    ("Shanhe codex: locked skill equipment pools and forged commands", ShanheCodexLoadoutChecks.LockedSkillsAndEquipmentStayOutOfAllRewardPathsAndForgedCommands),
    ("Shanhe codex: old options unrestricted cold checkpoint replay", ShanheCodexLoadoutChecks.OldOptionsRemainUnrestrictedThroughColdCheckpointReplay),
    ("Shanhe Huangkong: doubled discard quota actual payment and child return cold", ShanheHuangkongChecks.DoubledDiscardQuotaPaysFourWithoutChangingHandLimitAndResumesChildrenCold),
    ("Shanhe god faction: actual god general fallback public views native override and Baonue cold", ShanheGodFactionChecks.RealGodGeneralUsesScenarioFallbackForPublicFactionAndNativeBaonueCold),
    ("Shanhe god faction: null input hash session propagation and tampered battle rejection", ShanheGodFactionChecks.DefaultGodFactionPolicyFreezesHashesPassesSessionAndRejectsTamperedBattle),
    ("Shanhe Yaoli: live sources paid children and zero recovery cold", ShanheYaoliChecks.LiveSourcesAndPaidChildrenPreserveEligibilityAndZeroRecoveryCold),
    ("Shanhe Dong Ji: frozen HP equipment children and paid source invalidation cold", ShanheDongJiChecks.FrozenRecipientHpSurvivesEquipmentChildrenAndPaidSourceInvalidationCold),
    ("Liushi effect contract: rejects unpaid foreign and wrong-window definitions", LiushiEffectValidationChecks.RejectsUnpaidForeignAndWrongWindowDefinitions),
    ("Mou Lu Xun Mobile: physical Wenhe Chaos participant effect and exact parent cold return", CardGame.Core.Tests.MouLuXunMobileChecks.RealWenheChaosParticipantRecordsAndReturnsItsPhysicalParent),
    ("Virtual Slash targets: final appearance and common restrictions", VirtualSlashTargetChecks.FinalAppearanceAndCommonRestrictions),
    ("OL Lv Kai Tunan: converted and printed Slash exclude actual Kongcheng cold", OlLvKaiTunanSlashTargetChecks.ConvertedAndPrintedSlashExcludeActualKongchengCold),
    ("OL Huanpei: paid adjustment does not reoffer its spent Dodge cold", OlHuanpeiDodgeReturnChecks.PaidAdjustmentDoesNotReofferSpentDodgeCold),
    ("Mobile Shi Gao Xiang Chiyuan: requires an actual legal Slash target cold", MobileShiGaoXiangChiyuanTargetChecks.ChiyuanRequiresAnActualLegalSlashTargetCold),
    ("Native Cold: physical Slash existing family double Dodge bonus and elemental chain", NativeColdDamageChecks.PhysicalSlashUsesOldFamilyDoubleDodgeBonusAndElementalChain),
    ("Shanhe equipment forward: direct opening equipment empty deck and native theft", ShanheStartingResourceChecks.OpeningEquipmentDeckAndStolenWeaponStayNativeForward),
    ("Shanhe resources: flag flows across battles and legacy JSON stays unchanged", ShanheCampaignChecks.StartingResourceFlagFlowsAcrossBattlesAndKeepsLegacyJson),
    ("Shanhe resources: native use conversion response equipment and delayed exit cold", ShanheStartingResourceChecks.NewResourcesUseConversionDodgeAndEquipmentExitCold),
    ("Shanhe resources: claimed originals and legacy physical cards stay in circulation", ShanheStartingResourceChecks.ClaimedResourcesAndLegacyRecipeRetainTheirPhysicalCards),
    ("Shanhe resources: supplied Guhuo binds new use owner and failed declarations discard cold", ShanheStartingResourceDeclarationChecks.SuppliedGuhuoTracksItsNewUseOwnerAndFailedDeclarationStaysDiscardedCold),
    ("Shanhe rank: bonuses freeze once and legacy recipes stay unchanged", ShanheCampaignChecks.GeneralRankBonusesFreezeOnceAndLegacyRecipesStayUnchanged),
    ("Shanhe rank: current printed health fifth rank and explicit growth cold", ShanheCampaignChecks.CurrentRankHealthStartsFromPrintedHpAndRetainsExplicitGrowthCold),
    ("Shanhe rank: rebirth usage survives two battles victory defeat and cold", ShanheCampaignChecks.FifthRankRebirthUsageSurvivesTwoBattlesAndColdVictoryOrDefeat),
    ("Permanent Alcohol exchange: strict parser and registry reference boundaries", AlcoholSlashSkillReplacementValidationChecks.LoaderAndRegistryRejectInvalidPermanentAlcoholReplacementContracts),
    ("Shanhe recovery: paid dying Peach blood blade original dying cold", ShanheDamageReplacementChecks.PaidDyingPeachRecoveryStartsBloodBladeAndReturnsToOriginalDyingCold),
    ("Shanhe recovery: issued native Peach blood blade original use cold", ShanheDamageReplacementChecks.IssuedNativePeachRecoveryReturnsBloodBladeToOriginalUseCold),
    ("Shanhe observer: unknown public teams preserve identity privacy cold", ShanheObservedTacticChecks.UnknownPublicTeamsDoNotInferHiddenIdentityOrFactionCold),
    ("Shanhe team draw aura: source death loss before issue and frozen paid request cold", ShanheTeamTacticChecks.TeamDrawAuraRechecksBeforeIssueAndKeepsIssuedRequestsFrozenCold),
    ("Shanhe passives: delayed outcome inverts once without rewriting cards cold", ShanhePassiveTacticChecks.DelayedOutcomeInvertsOnceAcrossRealSourcesWithoutRewritingCardsCold),
    ("Shanhe battle: dynamic rosters private views team AI cold replay", ShanheBattleChecks.DynamicRostersPrivateViewsAndTeamAiColdReplay),
    ("Shanhe battle: invalid recipes external collection isolation", ShanheBattleChecks.RejectInvalidRecipesAndFreezeExternalCollections),
    ("Shenwu activity: real shared draft private rotated seats and replay", ShenwuActivityChecks.RealSharedDraftPrivacyRotatedSeatsEquipmentAndColdReplay),
    ("Shenwu field equipment: Qimen blocks the original Slash and Dustless keeps directed distance cold", ShenwuFieldEquipmentChecks.QimenAndDustlessUseTheirOriginalFieldEquipmentCold),
    ("Shanhe Gouxiang: actual equipped armor and Qinggang bypass cold", ShanheGouXiangFieldEquipmentChecks.MatchingDodgeUsesEffectiveArmorAndHonoursQinggangCold),
    ("Shanhe Sanshou armor: original equipped grant and actual damage cold", ShanheSanshouFieldEquipmentChecks.OriginalEquippedGrantPreventsOnlyWhileArmorIsEffectiveCold),
    ("Shanhe Huxin Mirror: original armor payment and decline cold", ShanheHuxinFieldEquipmentChecks.OriginalEquippedMirrorPaysOnceOrDeclinesCold),
    ("Shanhe Kunlun Mirror: original treasure grant learns and prevents native Duel cold", ShanheKunlunFieldEquipmentChecks.OriginalMirrorLearnsAndPreventsNativeDuelCold),
    ("Shanhe Duanhun: original weapon grant and scalar damage armor cold", ShanheDuanhunFieldEquipmentChecks.OnlyOriginalEquippedWeaponBypassesDamageArmorCold),
    ("Shenwu activity: leader victory waits for death children and extinction", ShenwuActivityChecks.LeaderVictoryWaitsForDeathChildrenAndAlliedExtinctionLoses),
    ("Shenwu NPC: Luanchang actual turn start end native AOE parents", ShenwuNpcChecks.LuanchangOwnStartAndActualEndKeepNativeAoeParents),
    ("Nian activity: real package rotated draft tier five death children and replay", NianPackageChecks.RealPackageRotatedDraftTierFiveDeathChildrenAndColdReplay),
    ("Nian activity: round bags preserve state across extras death skips and replay", NianActivityChecks.RoundBagsPreserveNativeStateAcrossExtrasDeathsAndCold),
    ("Nian clock: expiry retires paid physical Slash children and replay", NianActivityChecks.NativeClockExpiresPaidSlashChildWithoutRepaymentAndCold),
    ("Nian revival: shared three uses and real dead ally restoration", NianRevivalChecks.SharedRevivalRestoresRealDeadAllyThreeTimes),
    ("Nian clock: expiry retires paid revival children without refund", NianRevivalChecks.TimeoutCancelsPaidRevivalDrawWithoutRefundOrReplay),
    ("Nian clock: expiry disposes only the current judgment entity", NianRevivalChecks.TimeoutDisposesOnlyActiveJudgmentEntity),
    ("Nian revival: native draw attempt returns before physical cards", NianRevivalChecks.RevivalWaitsForNativeDrawAttemptBeforePhysicalCards),
    ("Cixiong multi target: staged choices current Slash cursor private cold", CixiongMultiTargetChecks.StagedChoicesKeepTheCurrentNativeSlashTargetAndColdReplay),
    ("Hulao rules: armor prevents whole large damage and coalition death supply", HulaoRuleChecks.AozhanPreventsWholeLargeDamageAndUnitedSuppliesSurvivors),
    ("Hulao rules: Xiuluo pays owned discard before real judgment", HulaoRuleChecks.XiuluoPaysNativeOwnedDiscardBeforeRemovingRealJudgment),
    ("Hulao transition: paid damage interrupts preserves zones and replay", HulaoTransitionChecks.PaidDamageInterruptsAtFourOrZeroPreservesZonesAndColdReplay),
    ("Hulao transition: real reshuffle interrupts and second waits for turn end", HulaoTransitionChecks.RealDrawShuffleInterruptsThenSecondShuffleWaitsForActualTurnEnd),
    ("Hulao transition: allied and final boss deaths finish children", HulaoTransitionChecks.AlliedAndFinalBossDeathsFinishChildrenBeforeVictory),
    ("Ghost rules: judgment discard and red black consequences use actual cards", GhostRuleChecks.GhostJudgmentDiscardAndRedBlackConsequencesUseActualCards),
    ("Jiange activity: five-tier players scaled NPCs private faction roster and replay", JiangeActivityChecks.SetupTiersTeamsPrivateRosterAndReplay),
    ("Jiange activity: Fuyou repeats one red trick use and replays", JiangeActivityChecks.RedTrickRepeatsOnePhysicalUseAndReplays),
    ("native logical discard invocations preserve whole mixed and cross-prompt costs", NativeLogicalDiscardChecks.WholeLogicalDiscardsKeepCrossPromptAndMixedMaterialInvoicesCold),
    ("native effective faction changes preserve avatar declarations and setup boundaries", NativeFactionChecks.AvatarAcquisitionRedeclarationSourceLossAndSetupCold),
    ("actual phase end: six actual phases typed cold returns skip and restoration", ActualPhaseEndChecks.SixActualPhaseEndsKeepTypedColdReturnsAndSkipRestorationBoundaries),
    ("Boundary Mobile Zhu Huan Fenli: skipped owned Draw has no actual phase end cold", BoundaryMobileZhuHuanFenliDrawChecks.SkippedOwnedFenliDrawDoesNotEndAnActualDrawCold),
    ("Card OL Jie Zhu Huan: Fenli accepts empty equipment tie and Pingkou finishes ordered damage cold", CardOlJieZhuHuanChecks.FenliSkipsEmptyEquipmentTieAndPingkouResolvesChosenTargets),
    ("Card OL Jie Zhu Huan: Pingkou executes a Draw skipped by Supply Shortage cold", CardOlJieZhuHuanChecks.PingkouCanExecuteDrawSkippedBySupplyShortage),
    ("Card OL Jie Zhu Huan: Pingkou returns from repeated interactive Play cold", CardOlJieZhuHuanChecks.PingkouReturnsFromAnInteractiveRepeatedPlayPhase),
    ("Card OL Jie Zhu Huan: nested Play returns to Pingkou and the original Ending cold", CardOlJieZhuHuanChecks.NestedPlayReturnsToPingkouAndOriginalEnding),
    ("Card OL Jie Zhu Huan: Pingkou returns from repeated interactive Discard cold", CardOlJieZhuHuanChecks.PingkouReturnsFromAnInteractiveRepeatedDiscardPhase),
    ("Card OL Jie Zhu Huan: Pingkou returns from repeated Judgment cold", CardOlJieZhuHuanChecks.PingkouReturnsFromARepeatedJudgmentPhase),
    ("Native recast invocation: single and whole group are distinct", NativeRecastInvocationChecks.NativeSingleAndWholeGroupAreDistinct),
    ("Native recast invocation: paid loss death and zero draw cold", NativeRecastInvocationChecks.PaidLossAndDeathKeepZeroDrawCompletionCold),
    ("Saying native supply: zero suppliers preserve foreign actor and native return cold", Batch49NativeSupplyChecks.SayingZeroSuppliersKeepForeignActorAndNativeReturnsCold),
    ("Batch51 native boundary: dynamic Leiluan admission and legacy fingerprints", Batch51NativeBoundaryChecks.LeiluanPolicyKeepsDynamicAdmissionAndLegacyFingerprints),
    ("Native draw attempt: private decision and actual result cold", NativeDrawAttemptChecks.ProgramDrawWaitsForPrivateDecisionAndBindsOnlyActualCardsCold),
    ("Native draw attempt: sequential recipients and actual gain observers cold", NativeDrawAttemptChecks.SelectedRecipientsWaitForEachActualDrawAndObserverCold),
    ("Native draw attempt: zero request and absent capability", NativeDrawAttemptChecks.ZeroRequestAndAbsentCapabilityKeepSynchronousDrawContract),
    ("Native draw attempt: actual normal extra and skipped phases cold", NativeDrawAttemptChecks.ActualNormalAndExtraDrawWaitForExactAttemptCold),
    ("Native card draw: DrawTwo attempts actual gain children and repeated effects cold", NativeDrawCardEffectChecks.NativeDrawTwoWaitsForAttemptAndActualGainChildrenCold),
    ("Native card draw: Zenrun replaces DrawTwo without forged draws cold", NativeDrawCardEffectChecks.ZenrunReplacesNativeDrawTwoWithoutForgingDrawMaterialsCold),
    ("Native card draw: unnullifiable repeated DrawTwo effect identity cold", NativeDrawCardEffectChecks.UnnullifiableRepeatedNativeDrawTwoKeepsIssuedEffectIdentityCold),
    ("Native discard projection: fixed and variable collections retain native payment cold", NativeCollectedDiscardProjectionChecks.FixedAndVariableNativeCollectionsPublishRemainingBoundsAndFinish),
    ("Native discard projection: Cao Xian adjustment and target batch cold", NativeCollectedDiscardProjectionChecks.CaoXianAdjustmentAndTargetDiscardPreserveNativeCollectionCold),
    ("Native additional discard: Jianzhuan whole fixed set and separate recast cold", NativeAdditionalDiscardChecks.JianzhuanFixedDiscardProjectsWholeSetAndKeepsRecastSeparateCold),
    ("Native additional discard: Li Yi two card group and paid child cold", NativeAdditionalSelfDiscardChecks.LiYiTwoCardGroupSelectionAndPaidChildCold),
    ("OL Li Yi Chanshuang: native Dodge prevents underfilled second discard cold", OlLiYiChanshuangCompleteDiscardChecks.PostSlashDodgeCannotFundTheSecondDiscardCold),
    ("OL Li Yi Zhanjin: Armor bone preserves native Stone Axe range cold", OlLiYiZhanjinBoneChecks.ZhanjinKeepsStoneAxeWithArmorBoneCold),
    ("OL Li Yi Zhanjin: occupied Weapon bone suppresses native Stone Axe cold", OlLiYiZhanjinBoneChecks.ZhanjinIsSuppressedByOccupiedWeaponBoneCold),
    ("Anniversary Xiahou En Chijian: follows occupied Weapon slot and real armor cold", AnniversaryXiahouEnChijianBoneChecks.ChijianUsesActualWeaponSlotAndArmorCold),
    ("Native additional discard: Yang Feng self group and foreign opaque cold", NativeAdditionalSelfDiscardChecks.YangFengSelfGroupKeepsForeignOpaqueAndColdPayment),
    ("OL Yang Feng Qujia: completed turn grants two native Slashes cold", OlYangFengQujiaNumericChecks.CompletedTurnGrantPaysTwoNativeSlashesCold),
    ("Native additional discard: Bijing whole discard paid batch cold", NativeAdditionalSelfDiscardChecks.BijingBuffersWholeDiscardAndResumesPaidBatchCold),
    ("Xie Ling Yu: paid children replacement source loss death and privacy cold", XieLingYuChecks.XinyouPaidChildrenReplacementSourceLossDeathAndInputPrivacyCold),
    ("Tao Qian: per recipient native draw replacement paid rights cold", CardGame.Core.Tests.TaoQianChecks.WenrenPerRecipientNativeDrawReplacementPaidRightsCold),
    ("Le Da Qiao Zixi: final targets responses source rights and input privacy cold", CardGame.Core.Tests.LeDaQiaoZixiChecks.ZixiFinalTargetsResponsesSourceRightsAndInputPrivacyCold),
    ("Le Da Qiao Zixi: equipped Qin Lion returns original recovery cold", CardGame.Core.Tests.LeDaQiaoZixiChecks.ZixiPlacementOriginalSilverLionRecoveryCold),
    ("Wu Guan Yu Wuyou: later phase names native responses and supplied use cold", CardGame.Core.Tests.WuGuanYuWuyouChecks.WuyouLaterPhaseNamesNativeResponsesAndProvidedUseCold),
    ("Wu Guan Yu Juewu: original Wooden Ox grain pays native Slash cold", WuGuanYuJuewuWoodenOxChecks.JuewuUsesTheOriginalRankTwoGrainCold),
    ("Le Diao Chan: retained show native basic trick delayed equipment cold", CardGame.Core.Tests.LeDiaoChanChecks.DiouRetainedShowNativeBasicTrickDelayedAndEquipmentCold),
    ("Mou Xiahou Shi Mobile: Yanyu real discard actual Play quota whole turn late inserted support cold", CardGame.Core.Tests.MouXiahouShiYanyuChecks.ActualDiscardPhaseQuotaWholeTurnInsertedSupportCold),
    ("Mou Xiahou Shi Mobile: Qiaoshi native recovery replacement paid children source loss cold", CardGame.Core.Tests.MouXiahouShiQiaoshiChecks.NativeRecoveryReplacementPaidChildrenSourceLossAndCold),
    ("Mou Yuan Shao Mobile: any pair native Arrow responses independent actual turn caps and Lord targets", CardGame.Core.Tests.MouYuanShaoMobileChecks.AnyPairNativeArrowResponsesIndependentTurnCapsAndLordTargets),
    ("Mou Zhu Rong Mobile: native designation contest deferred damage and outside Assault gift", CardGame.Core.Tests.MouZhuRongMobileChecks.NativeDesignationContestDeferredDamageAndOutsideAssaultGift),
    ("Mou Da Qiao Mobile: native Guose mode budget removal and Heart Liuli issued Play", CardGame.Core.Tests.MouDaQiaoMobileChecks.NativeGuoseModeBudgetRemovalAndHeartLiuliIssuedPlay),
    ("OL Mo Zhang Fei: mandatory identity mixed native targets and counterspell Cold", CardGame.Core.Tests.OlMoZhangFeiChecks.MandatoryIdentityMixedNativeTargetsAndCounterspellCold),
    ("OL Mo Zhang Fei forward: cumulative Slash Duel armor both directions and once", CardGame.Core.Tests.OlMoZhangFeiChecks.CumulativeSlashAndDuelDamageCountsArmorBothDirectionsAndEntersOnceForward),
    ("Mou Pang Tong Mobile: ordered native Niepan upgrade all target discard cold", CardGame.Core.Tests.MouPangTongMobileChecks.OrderedNativeNiepanUpgradeAndAllTargetDiscardCold),
    ("Mou Meng Huo Mobile: native attribution charge phase and paid recipient cold", CardGame.Core.Tests.MouMengHuoMobileChecks.NativeAttributionChargePhaseAndPaidRecipientCold),
    ("Mou Zhou Yu Mobile: actual covered payment returns to target cold", MouZhouYuMobileChecks.ActualCoveredPaymentReturnsToTargetCold),
    ("Mou Gongsun Zan OL: equal range native Slash and next actual Play expiry Cold", CardGame.Core.Tests.MouGongsunZanOlChecks.EqualRangeNativeSlashAndNextActualPlayExpiryCold),
    ("Mou Jiang Wei Mobile: real requested Slash gift charge awakening and Beifa Cold", CardGame.Core.Tests.MouJiangWeiMobileChecks.RealRequestedSlashGiftChargeAwakeningAndBeifaCold),
    ("Mou Hua Xiong OL: native committed pair and persistent directional tickets Cold", CardGame.Core.Tests.MouHuaXiongOlChecks.NativeCommittedPairMutualUseAndPersistentDirectionalTicketsCold),
    ("Issued attack completion: frame owned committed and completed windows cold", CardGame.Core.Tests.MouHuaXiongOlChecks.StandardIssuedAttackCompletionIsFrameOwnedCold),
    ("Card damage adjustments: paid use target current damage and cold", CardDamageAdjustmentChecks.PaidUseAndTargetBonusesRemainSeparateFromCurrentDamageCold),
    ("Card damage adjustments: signed recipient adjustment and compensation replay cold", ProgramExactDamageAdjustmentChecks.SignedAdjustmentKeepsExactDuelAndAwardAcrossColdReplay),
    ("Card damage adjustments: source-less reduction skips the missing award and replays cold", ProgramExactDamageAdjustmentChecks.SourceLessAdjustmentSkipsOnlyMissingSourceAwardCold),
    ("Card damage adjustments: AI reduces own damage and declines the remembered increase", ProgramExactDamageAdjustmentChecks.AiReducesOwnDamageThenDeclinesRememberedIncrease),
    ("Card Sima Fu: embedded Panxiang registration, awards and memory replay cold", CardSimaFuDamageChecks.EmbeddedAdjustmentLeavesExactAwardsAndMemoryAfterColdReplay),
    ("Card Sima Fu: Chenjie remembers adjusted victims cold", CardSimaFuDamageChecks.ChenjieRemembersAdjustedVictimsCold),
    ("Card Sima Fu: Chenjie draws with empty zones cold", CardSimaFuDamageChecks.ChenjieDrawsWithEmptyZonesCold),
    ("Card Chen Shi: round suit choice restricts actual use and resets cold", CardChenShiSuitChecks.RoundSuitChoicesPreserveUseResponseAndResetCold),
    ("Card Chen Shi: grouped Dodge observes the round use suit restriction", CardChenShiGroupedResponseChecks.TwoMaterialDodgeRespectsRoundSuitChoice),
    ("Card Duan Qiao Xiao: judgment branches and next actual turn expiry", CardDuanQiaoXiaoJudgmentChecks.JudgmentGrantsOneBranchUntilNextOwnActualStart),
    ("Card Duan Qiao Xiao Caizhuang: paid discard and individual native draws to distinct suits cold", CardDuanQiaoXiaoCaizhuangChecks.CaizhuangCountsActualPaidCardsAndRepeatsNativeDrawOneCold),
    ("Card Duan Qiao Xiao Caizhuang: redirected material keeps drawing to distinct suits cold", CardDuanQiaoXiaoCaizhuangChecks.CaizhuangContinuesAfterARealDrawMaterialIsRedirected),
    ("Card Chen Tai: exact recast, original Duel damage and Ending use-category draw cold", CardChenTaiChecks.JiuxianRecastsAndUsesOriginalDuelBeforeShenyongCold),
    ("Card Xi Zheng Danyi: immediate actual use targets and awaited Draw cold", CardXiZhengChecks.DanyiUsesOnlyImmediateActualUseTargetsCold),
    ("Anniversary Jie Ju Shou Jianying: actual uses across turns cold", AnniversaryJieJuShouChecks.JianyingComparesActualUsesAcrossTurnsCold),
    ("Anniversary Jie Ju Shou Jianying: native counterspell cold", AnniversaryJieJuShouChecks.JianyingMatchesNativeNullificationCold),
    ("Anniversary Jie Ju Shou Shibei: only first two injuries cold", AnniversaryJieJuShouChecks.ShibeiOnlyChangesFirstTwoInjuriesCold),
    ("Anniversary Jie Fu Huang Hou: physical Slash gift, refusal and other editions cold", CardAnniversaryJieFuHuangHouChecks.PhysicalSlashGiftRefusalAndOldEditionCold),
    ("Anniversary Jie Fu Huang Hou: virtual Slash only blocks the added target cold", CardAnniversaryJieFuHuangHouChecks.ShensuVirtualSlashBlocksOnlyAddedTargetCold),
    ("Anniversary Jie Xu Sheng: private equipment choice, draw and return cold", AnniversaryJieXuShengChecks.MixedHoldPrivateEquipmentDiscardDrawAndReturnCold),
    ("Anniversary Jie Xu Sheng: stop early, no damage bonus and trick-only draw", AnniversaryJieXuShengChecks.BasicOnlyStopsEarlyWithoutDamageBonus),
    ("Anniversary Jie Cao Zhi: play Wine adds one Slash cold", AnniversaryJieCaoZhiChecks.PlayWineAddsOneSlashCold),
    ("Anniversary Jie Cao Zhi: dying Wine carries to own turn cold", AnniversaryJieCaoZhiChecks.DyingWineCarriesToOwnTurnCold),
    ("Anniversary Jie Cao Rui: first Mingjian damage offers the giver Huituo cold", AnniversaryJieCaoRuiChecks.MingjianFirstDamageBelongsToGiverCold),
    ("Anniversary Jie Zhang Chun Hua: Wine Slash doubles and rewrites Jueqing cold", AnniversaryJieZhangChunHuaChecks.WineSlashDoublesAndRewritesCold),
    ("Anniversary Jie Zhang Chun Hua: dying payment resumes the original Slash cold", AnniversaryJieZhangChunHuaChecks.DyingPaymentResumesOriginalSlashCold),
    ("Anniversary Jie Zhang Chun Hua: chained damage checks the rewritten policy cold", AnniversaryJieZhangChunHuaChecks.ChainedDamageUsesRewrittenPolicyCold),
    ("Anniversary Jie Liu Feng: one own pile cost stops at current HP cold", AnniversaryJieLiuFengChecks.OwnPileSlashPaysOneAndStopsAtCurrentHpCold),
    ("Anniversary Jie Liu Feng: another player still pays two public cards cold", AnniversaryJieLiuFengChecks.ForeignPileSlashStillCostsTwoCold),
    ("Anniversary Jie Liu Feng: Borrowed Sword uses the pile and keeps the equipment cold", AnniversaryJieLiuFengChecks.BorrowedSwordUsesOneInverseAndKeepsWeaponCold),
    ("Anniversary Jie Liu Feng: Qinglong follow-up uses one Inverse cold", AnniversaryJieLiuFengChecks.QinglongUsesOneInverseAfterDodgeCold),
    ("Anniversary Jie Liu Feng: shared foreign pile responds to Luanwu without a hand Slash cold", PublicPileRequestedSlashChecks.LuanwuUsesForeignPileWithoutHandSlashCold),
    ("Anniversary Jie Sun Deng: Kuangbi matches use suits and clears on the original Play phase cold", AnniversaryJieSunDengChecks.ResolvesSuitDrawsAndClearsPileEachPlayCold),
    ("Anniversary Jie Sun Deng: Kuangbi matching payment before equipment placement cold", AnniversaryJieSunDengChecks.ChoosesOnlyMatchingCardsBeforeEquipmentPlacementCold),
    ("Anniversary Jie Sun Deng: Kuangbi group and counterspell uses spend once each cold", AnniversaryJieSunDengChecks.GroupUseAndNativeCounterspellEachSpendOnceCold),
    ("Anniversary Jie Sun Deng: Kuangbi use and phase-end movement windows cold", AnniversaryJieSunDengChecks.MovementWindowsBelongToUseAndPhaseEndCold),
    ("Anniversary Jie Sun Deng: Kuangbi skip and refusal preserve classic next-turn return", AnniversaryJieSunDengChecks.AllowsSkippingAndDecliningWithoutChangingClassicKuangbi),
    ("Anniversary Jie Liu Chen: Zhanjue counts owner draws and resets each Play cold", AnniversaryJieLiuChenZhanjueChecks.CountsOwnerDrawsAndResetsEachPlayCold),
    ("Anniversary Jie Liu Chen: Qinwang collects rewards and excludes only gifts from Duel cold", AnniversaryJieLiuChenQinwangChecks.LordCollectsRewardsAndExcludesOnlyGiftsFromDuelCold),
    ("Anniversary Jie Liu Chen: Qinwang refusal optional reward and lord restriction", AnniversaryJieLiuChenQinwangChecks.RefusalOptionalRewardAndLordRestriction),
    ("Anniversary Jie Liu Chen: Qinwang gifts alone cannot pay for a Duel", AnniversaryJieLiuChenQinwangChecks.GiftsAloneCannotPayForDuel),
    ("Anniversary Jie Sima Lang: Junbing compares current participant HP and draws for self cold", AnniversaryJieSimaLangJunbingChecks.EndingUsesParticipantsCurrentHpAndSelfDrawCold),
    ("Anniversary Jie Sima Lang: Junbing allows declining or returning the full gift cold", AnniversaryJieSimaLangJunbingChecks.ForeignGiftOptionalOrExactReturnCold),
    ("Anniversary Jie Sima Lang: Quji draws for still wounded recipients before losing HP cold", AnniversaryJieSimaLangQujiChecks.DrawsOnlyForStillWoundedTargetsBeforeBlackPenaltyCold),
    ("Card damage adjustments: pending amount and terminal skill replacement validate together", ProgramExactDamageAdjustmentChecks.PendingAmountAndReplacementValidateTogether),
    ("Elite Shi Yu Ji: split gift and Dodge rewards stay with their edition cold", EliteShiYuJiChecks.SplitGiftAndDodgeRewardsStayWithTheirEditionCold),
    ("Skill program reuse: sections retain inline semantics and hashes", SkillProgramReuseChecks.ReusesSectionsWithInlineSemantics),
    ("Skill program reuse: an activation accepts one unambiguous insertion", SkillProgramReuseChecks.ReusesAnActivationWithOneInsertion),
    ("Card Xi Zheng Wencan: per-target discard and directed actual-turn allowance cold", CardXiZhengChecks.WencanSettlesEachTargetAndExpiresWithOriginalTurnCold),
    ("Anniversary Jie Yu Jin Zhenjun: both own phases and actual paid card categories cold", AnniversaryJieYuJinChecks.Run),
    ("Card Luo Tong: matching damage reversals expire on actual turn and replay cold", CardLuoTongDamageChecks.MatchingDamageReversalsAndActualTurnResetReplayCold),
    ("Card Luo Tong Renzheng: reduced and prevented native damage settles before the forced Draw cold", CardLuoTongRenzhengChecks.RenzhengObservesNativeReductionsAndPreventionsCold),
    ("Card Jie Zhong Hui: foreign turn actor and tied owner place authority", CardJieZhongHuiAuthorityChecks.ForeignTurnActorAndTiedOwnerPlaceExactAuthority),
    ("Card Jie Zhong Hui: incoming damage points offer authority independently", CardJieZhongHuiAuthorityChecks.IncomingDamageOffersEachPointSeparately),
    ("Card Jie Zhong Hui: real preparation awakening consumes its game quota", CardJieZhongHuiAwakeningChecks.ThreeAuthorityAwakensOnceAtActualPreparationCold),
    ("Card Jie Zhong Hui: random Paiyi payment and frozen follow-up cold", CardJieZhongHuiPaiyiChecks.RandomPaymentAndFrozenFollowUpReplayCold),
    ("Card Anniversary Jie Zhong Hui: Quanji distinguishes taking, giving and damage points", CardAnniversaryJieZhongHuiChecks.QuanjiDistinguishesTakingGivingAndEachDamagePoint),
    ("Card Anniversary Jie Quan Cong: native Yaoming options used and reset cold", CardAnniversaryJieQuanCongChecks.YaomingOptionsSettleOncePerActualTurnCold),
    ("Card Anniversary Jie Gu Yong: Shenxing and Bingyi settle by actual phase and revealed hand cold", CardAnniversaryJieGuYongChecks.ShenxingAndBingyiUseActualPhaseAndRevealedHandCold),
    ("Card Anniversary Jie Cao Zhang: Jiangchi options and actual Play Slash lifetime cold", CardAnniversaryJieCaoZhangChecks.JiangchiThreePlayBranchesAndExactSlashLifetimeCold),
    ("Card Anniversary Jie Zhong Hui: Zili gives both benefits and Paiyi renews each option in an inserted Play", CardAnniversaryJieZhongHuiChecks.ZiliPaysBothBenefitsAndPaiyiRenewsEachOptionInAnInsertedPlay),
    ("Card Anniversary Jie Cao Chong: exact thirteen restores after the physical award cold", CardAnniversaryJieCaoChongChecks.ExactThirteenAwardRestoresAfterNativeGainCold),
    ("Card Anniversary Jie Guo Huai: Jingce awards actual phases after Ending cold", CardAnniversaryJieGuoHuaiChecks.JingceRunsActualPhasesAfterEndingCold),
    ("Card Anniversary Jie Wen Pin: equal HP Zhenwei settles both native branches cold", CardAnniversaryJieWenPinChecks.EqualHpProtectionSettlesNativeBranchesCold),
    ("Card Anniversary Jie Wu Guo Tai: Buyi rewards only the last actual discarded hand card cold", CardAnniversaryJieWuGuoTaiBuyiChecks.BuyiRewardsOnlyTheLastDiscardedHandCardAfterRecoveryCold),
    ("Card Anniversary Jie Wu Guo Tai: Ganlu settles the equipment swap before hand discard", CardAnniversaryJieWuGuoTaiGanluChecks.GanluUsesSettledEquipmentAndLostHp),
    ("Card Shi Yan Liang: damaged hand has native Slash identity and printed recast", CardShiYanLiangIdentityChecks.DamagedHandUsesSlashIdentityButKeepsPrintedRecast),
    ("Card Shi Yan Liang: consecutive use draws once within the original Play", CardShiYanLiangRepeatedTargetChecks.ConsecutiveUsesDrawOnceAndDoNotCrossActualPlayPhases),
    ("Card Shi Yan Liang: fresh targets preserve Slash and Alcohol quotas", CardShiYanLiangQuotaChecks.FreshTargetsPreserveNativeQuotaUntilPositiveDamage),
    ("Card Shi Wen Chou: actual damage lifts hand identity for only its recipient", CardShiWenChouIdentityChecks.PositiveDamageLiftsOnlyTheRecipientHandIdentityCold),
    ("Card Shi Wen Chou: compulsory targets respect original legality and actual damage", CardShiWenChouTargetChecks.MandatoryTargetsRespectDamageAndNativeLegalityCold),
    ("Card Shi Wen Chou: Lunzhan repeats common targets in one Duel and restores its native continuations", CardShiWenChouLunzhanChecks.RepeatedTargetsAndLastHandFollowUpSurviveReplay),
    ("Card Shi Wen Chou: Lunzhan reads the previous actual use across turns", CardShiWenChouLunzhanChecks.PreviousPaidUseAcrossActualTurnsOffersLunzhan),
    ("Card mobile Jie Guo Huanghou: public declaration binds the holder's original hand card", CardMobileJieGuoHuanghouChecks.RevealDeclareAndUseRetainOriginalHandEntity),
    ("Card mobile Jie Guo Huanghou: Danxin settles its draw and a foreign exact-hand trick", CardMobileJieGuoHuanghouChecks.DanxinDrawAndForeignDrawTwoReturnToOriginalDuel),
    ("Card Anniversary Jie Guo Huang Hou: nearest other declares the exact shown card", CardAnniversaryJieGuoHuangHouChecks.InitialDeclarationUsesTheOriginalShownCardAndNearestOther),
    ("Card Anniversary Jie Guo Huang Hou: counterspell use and played Duel Slash differ", CardAnniversaryJieGuoHuangHouChecks.NativeCounterspellIsUseWhileDuelSlashIsPlayed),
    ("Card Anniversary Jie Guo Huang Hou: returned hand entity does not regain its declaration", CardAnniversaryJieGuoHuangHouChecks.ReenteringHandDoesNotReviveTheDeclaredConversion),
    ("Card Anniversary Jie Guo Huang Hou: two Danxin upgrades and category quotas use actual Play", CardAnniversaryJieGuoHuangHouChecks.DanxinUpgradesDeclarationsAndEachCategoryRenewsInAnInsertedPlay),
    ("Card Shi Dian Wei: Kuangji pays one holder and slashes another with replay", CardShiDianWeiChecks.KuangjiPaysOneHolderAndSlashesAnotherWithReplay),
    ("Card Shi Dian Wei: native Silver Lion recovery precedes Kuangji Slash and reward", CardShiDianWeiChecks.KuangjiSilverLionSettlesDiscardBeforeSlashReward),
    ("Card Shi Dian Wei: lethal Kuangji HP loss returns through native rescue", CardShiDianWeiChecks.KuangjiLethalLossResumesTypedActivationAfterRescue),
    ("Card Shi Dian Wei: Huirui counts actual designations and expires on the target's turn", CardShiDianWeiChecks.HuiruiUsesDamageCardOccurrencesAndExpiresAtTargetsTurnEnd),
    ("Card Jie Ma Su: Sanyao settles exact costs and keeps all chosen highest opponents", CardJieMaSuChecks.SanyaoPaysExactCardsAndHitsTiedHighestOtherSeats),
    ("Card Jie Ma Su: Zhiman prevents Sanyao damage and moves an actual zone card", CardJieMaSuChecks.ZhimanPreventsSanyaoDamageAndTakesActualZoneCard),
    ("Card OL Jie Zhu Ran: Danshou settles each option before its numbered cost", CardOlJieZhuRanChecks.DanshouEachOptionResolvesBeforeItsOwnCost),
    ("Card OL Jie Zhu Ran: last Hand loss delegates only the original effect", CardOlJieZhuRanChecks.LastHandRelaysOnlyOriginalEffectToOtherActor),
    ("Card Jie Xun You: Zhiyu color and exact paid Qice allowance", CardJieXunYouChecks.ZhiyuColorControlsRecoveryAndPaidQiceAllowance),
    ("Card Jie Xun You: off-turn Zhiyu with empty source preserves the next own allowance", CardJieXunYouChecks.OffTurnSameColorWithoutSourceCardsPersistsThroughNextOwnTurn),
    ("Card Jie Zhuge Dan: Gongao rewards other seats at first actual dying", CardJieZhugeDanChecks.GongaoRewardsEachOtherSeatOnlyOnItsFirstActualDying),
    ("Card Jie Zhuge Dan: Gongao keeps first dying through mandatory Buqu rescue", CardJieZhugeDanChecks.GongaoKeepsFirstDyingThroughMandatoryBuquRescue),
    ("Card Jie Zhuge Dan: Juyi awakens and Weizhong draws on both maximum HP directions", CardJieZhugeDanChecks.JuyiFillsHandBeforeGrantingWeizhongForBothMaximumHpDirections),
    ("Card Jie Ma Zhong: Fuman exact gifts, per-target use, and discard rewards", CardJieMaZhongChecks.FumanUsesExactDiscardEntitiesAndLimitsEachRecipient),
    ("Card Jie Ma Zhong: Fuman rewards an actual Duel response", CardJieMaZhongChecks.FumanCountsNativeDuelResponseAsPlayingTheGiftedSlash),
    ("Card Jie Ma Zhong: Fuman self gift and recipient turn expiry", CardJieMaZhongChecks.FumanSelfGiftSurvivesIssuingTurnAndExpiresAfterRecipientsNextTurn),
    ("Card Jie Ma Zhong: Fuman distinguishes successful and failed declarations", CardJieMaZhongChecks.FumanDeclarationPaysDonorOnlyForAGenuineChallengedUse),
    ("Card Jie Han Hao Shi Huan: Shenduan admits the original black equipment discard", CardJieHanHaoShiHuanChecks.ShenduanUsesBlackEquipmentButNotBlackTrickCold),
    ("Card Jie Han Hao Shi Huan: Yonglue uses range after foreign phase-start discard", CardJieHanHaoShiHuanChecks.YonglueUsesTheRangeAfterDiscardAtForeignPhaseStartCold),
    ("Card Jie Han Hao Shi Huan: Yonglue opens all six foreign phases", CardJieHanHaoShiHuanChecks.YonglueOpensAllSixForeignPhases),
    ("Card Jie Han Hao Shi Huan: lethal Yonglue openings finish the foreign turn", CardJieHanHaoShiHuanChecks.YonglueLethalOpeningsFinishTheForeignTurn),
    ("Card Jie Gongsun Yuan: single-color Huaiyi increases the current Play phase limit", CardJieGongsunYuanChecks.OneColorDrawsAndAllowsOneMoreUseInTheSamePlayPhase),
    ("Card Jie Gongsun Yuan: mixed-color Huaiyi uses real discard and gain counts", CardJieGongsunYuanChecks.TwoColorsTakeAtMostThePaidCountAndLoseHpOnlyAfterTwoGains),
    ("Card Jie Gongsun Yuan: reveal child cannot add fresh cards to the color cost", CardJieGongsunYuanChecks.RevealChildCannotAddFreshCardsToTheColorPayment),
    ("Card Jie Guo Tu Feng Ji: Jigong uses actual Play damage for its hand limit and recovery", CardJieGuoTuFengJiChecks.JigongUsesPhaseDamageForItsLimitAndRecovery),
    ("Card Jie Guo Tu Feng Ji: Jigong recovery counts cards drawn from an exhausted deck", CardJieGuoTuFengJiChecks.JigongCountsCardsActuallyDrawnWithAnExhaustedDeck),
    ("Card Jie Guo Tu Feng Ji: Jigong retains the damage of its issuing Play phase", CardJieGuoTuFengJiChecks.JigongKeepsItsDamageScopedToTheIssuingPlay),
    ("Card Jie Guo Tu Feng Ji: Jigong recovers after the foreign phase sponsor dies", CardJieGuoTuFengJiChecks.JigongRecoversAfterTheForeignPhaseSponsorDies),
    ("Card Jie Guo Tu Feng Ji: Shifei keeps judgment cards out of the native Dodge payment", CardJieGuoTuFengJiChecks.ShifeiDiscardsAHiddenHandCardWhileLeavingJudgmentIntact),
    ("Rule interaction review: Dangxian followed by Guanwei", RuleInteractionReviewChecks.NestedPlay),
    ("Rule interaction review: Zhenjun discards forged equipment", RuleInteractionReviewChecks.DiscardForgedArmor),
    ("Rule interaction review: Longyin matches destroyed discard", RuleInteractionReviewChecks.MatchingRankAfterDestruction),
    ("Rule interaction review: Kuangji keeps bones hidden", RuleInteractionReviewChecks.ConcealedBone),
    ("Rule interaction review: Qianxi permits mixed Leiluan pairs", RuleInteractionReviewChecks.MixedColorDodge),
    ("Card Jie Ma Dai: Qianxi limits matching hand responses and the chosen armor", CardJieMaDaiChecks.QianxiSuppressesTheMatchingArmorAndHandCards),
    ("Card Jie Ma Dai: Qianxi draws twice per actual target recovery within the original turn", CardJieMaDaiChecks.QianxiDrawsForEveryActualTargetRecoveryOnlyDuringItsTurn),
    ("Card Jie Ma Dai: Qianxi checks the complete native Zhangba response pair", CardJieMaDaiChecks.QianxiChecksAllTheMaterialsOfOneZhangbaResponse),
    ("Card Overseas Jie Ma Dai: Qianxi carries the opposite color through the marked target's Ending cold", CardOverseasJieMaDaiChecks.SlashToMarkedTargetIssuesOppositeColorUntilTheirNextEndingCold),
    ("Shi Cao Shuang Ni Zun: retrieved entity adds damage only to its own holder cold", MobileShiCaoShuangNiZunOwnerChecks.RetrievedEntityAddsDamageOnlyToItsOwnHolderCold),
    ("Applied response color: real private take frozen holder native damage source loss and turn expiry cold", AppliedResponseColorChecks.ActualPrivateTakeFreezesColorAndSharesNativeAndDamageMatchingCold),
    ("Response rules: native dynamic predicates and nested use isolation cold", CardResponseRuleChecks.PoxiDoesNotLeakIntoCuixinNestedUseAndGanjueUsesPrintedSuitCold),
    ("Response rules: direct Duel owner direction and instruction scope", CardGame.Core.Tests.MouHuaXiongOlChecks.SharedResponseQueriesBindTheActualDirectDuelInstruction),
    ("Response rules: Yingbo all audience native Duel and gift cold", CardResponseRuleChecks.YingboAllAudienceBlocksRealDuelAndNonTargetCounterspellCold),
    ("Response rules: Qiaoli armor forbids before native counterspell cold", CardResponseRuleChecks.QiaoliArmorSignsAllAudienceBeforeNativeCounterspellCandidatesCold),
    ("Response rules: Wuqian ordinary JSON suffix and source loss cold", CardGame.Core.Tests.MouHuaXiongOlChecks.WuqianResponseRulesRunAsOrdinaryJsonSuffixCold),
    ("Mou Dong Zhao OL: real damage gift and native suit-loss obligation Cold", CardGame.Core.Tests.MouDongZhaoOlChecks.RealDamageGiftAndNativeSuitLossObligationCold),
    ("Mou Dong Zhao OL Yishi: moves a concealed bone and grants its actual suit cold", MouDongZhaoYishiBoneChecks.YishiMovesOtherOwnersBoneAndGrantsItsSuitCold),
    ("Mou Gongsun Zan Mobile: real Hu original Played and Hand conversions Round charge Cold", CardGame.Core.Tests.MouGongsunZanMobileChecks.RealHuOriginalPlayedAndHandConversionsWithRoundChargeCold),
    ("Mou Xiao Qiao OL: real public Hand reveal returns and retained native uses Cold", CardGame.Core.Tests.MouXiaoQiaoOlChecks.RealMiluoRetainedUsesAndExternalRevealReturnCold),
    ("OL Mou Xiao Qiao Miluo: retained armor leaves only the delivered gift in the round roster cold", MouXiaoQiaoMiluoRetainedGiftChecks.RetainedArmorLeavesOnlyTheDeliveredGiftInTheRoundRosterCold),
    ("Mou Chen Lin Yaozuo: retained armor awards no first gift or hand-limit benefit cold", MouChenLinYaozuoRetainedGiftChecks.RetainedFirstContributionDoesNotWinOriginalInvitationCold),
    ("Mobile Shi Chen Jiao Qingyan: the same card's new hand entry does not revive the old lock cold", MobileShiChenJiaoQingyanChecks.SamePhysicalCardReturnedDoesNotReviveOldQingyanCold),
    ("Anniversary Chen Jiao Xieshou: nearby damage, victim choice and turn quota", AnniversaryChenJiaoChecks.NearbyDamageGivesVictimChoice),
    ("Anniversary Chen Jiao Qingyan: black target hand branches and turn quota", AnniversaryChenJiaoChecks.BlackTargetsUseCurrentHpAndHandLimit),
    ("Anniversary Chen Jiao Qizi: nearby Peach remains legal and remote Peach is blocked", AnniversaryChenJiaoChecks.OnlyNearbyDyingPeachRemainsLegal),
    ("Mou Xiao Qiao OL: real retained zero counterspell native node cold", CardGame.Core.Tests.MouXiaoQiaoOlChecks.RealRetainedZeroCounterspellKeepsItsHandEntityAndNativeNodeCold),
    ("Mou Wang Ling: real Ending gifts five-name awakening and duplicate retention Cold", CardGame.Core.Tests.MouWangLingChecks.ActualEndingGiftsFiveNamesAwakenAndRetainDuplicatesCold),
    ("Mou Liu Xie: native all-Hand adjustments and ordered rewards Cold", CardGame.Core.Tests.MouLiuXieChecks.NativeAllHandAdjustmentsAndOrderedRewardsCold),
    ("Mou Xu Sheng: native color-run benefits and mutual opposing-Hand choices Cold", CardGame.Core.Tests.MouXuShengChecks.NativeColorRunBenefitsAndMutualOpposingHandChoicesCold),
    ("Round ending: old round movement children and actual turn identity cold", RoundEndingChecks.OldRoundMovementChildrenAndColdKeepActualTurnIdentity),
    ("Round ending: pending closing extras skipped turns and population cold", RoundEndingChecks.PendingAndClosingExtraTurnsSkippedTurnsAndPopulationCold),
    ("Round ending: BeiMiHu prelude follows old round cold", RoundEndingChecks.BeiMiHuPreludeStartsOnlyAfterOldRoundEndingCold),
    ("Round ending: legacy round holds return before old round closes cold", RoundEndingChecks.LegacyRoundHoldsReturnBeforeOldRoundEndsCold),
    ("committed use contracts preserve immutable registration and response-use validation", ProgramCommittedUseContractChecks.RegistrationRejectsAmbiguousAndMutableContracts),
    ("program selection transforms requery facts without mutating sources", ProgramSelectionTransformChecks.CandidateTransformsRequeryFactsAndPreserveReadOnlySources),
    ("program selection relations preserve ordered pairs and card targets", ProgramSelectionTransformChecks.CorrelatedSelectionsPreserveOrderedPairsAndCardTargets),
    ("program selection ordering reads current ranks and preserves source order", ProgramSelectionTransformChecks.PindianOrderingUsesCurrentFactsWithoutMutatingInputs),
    ("program selection validation and target resolvers preserve ordered errors and isolated queries", ProgramSelectionValidationChecks.RegisteredValidationAndTargetResolversPreserveBoundaries),
    ("program selection registration preserves ordered stateless modules and failures", ProgramSelectionRegistrationChecks.CatalogRegistrationPreservesOrderFilteringAndFailures),
    ("program selection claimed sources preserve card and target stages", ProgramSelectionRegistrationChecks.ClaimedSourcesKeepCardAndTargetStagesSeparate),
    ("program selection sources requery private facts and freeze inputs", ProgramSelectionRegistrationChecks.ConvertedAndAllHandSourcesRequeryPrivateFacts),
    ("program insertions: scheduler ownership composes and suspends only original dying", ProgramInsertionChecks.SchedulerOwnershipComposesAndOnlySuspendsOriginalDying),
    ("Mode native pipeline: optional registrations preserve native ordering and per-match ownership", ModeNativePipelineChecks.OptionalRegistrationsShareNativeOrderingAndFreezePerMatch),
    ("Mode commands: reveal validation and lazy native host", ModePresentationChecks.RevealCommandRetainsPromptOrderAndLazyNativeHost),
    ("Mode damage pipeline: native priority and per-match rule isolation", ModeDamagePipelineChecks.AdditiveRulesPreserveNativeOrderAndMatchIsolation),
    ("Mode assembly: every registered mode cold construction and optional ports", ModeEntryAssemblyChecks.EveryRegisteredModeComposesWithoutLiveHostAccess),
    ("Mode cards: activity recast and independent basic play families", ModeCardRecastChecks.ActivityRecastAndBasicFamiliesKeepIndependentBoundaries),
    ("Mode activity policy: tier eligibility and allied damage cap ownership", ModeActivityPolicyChecks.TierEligibilityAndAlliedDamageCapsBelongToInstalledFeatures),
    ("Mode allegiance: identity faction privacy and duel relation boundaries", ModeAllegianceChecks.StandardPoliciesKeepPublicIdentityFactionAndDuelBoundaries),
    ("Mode setup: frozen private drafts use shared deterministic random", ModeSetupPlanChecks.FrozenPrivateDraftsUseSharedDeterministicRandom),
    ("Mode extensions: ordered native and external rules", ModeFlowExtensionChecks.NativeAndExternalRulesShareOrderedPipeline),
    ("Mode extensions: ordered runtime continuations", ModeFlowExtensionChecks.NativeAndExternalRuntimeHooksShareOrderedScheduler),
    ("Mode rules: frozen opening dependencies and deterministic initiative", ModeRuleSetChecks.FrozenOpeningDependenciesAndDeterministicInitiative),
    ("Mode rules: death objectives preserve encounter and ranking boundaries", ModeRuleSetChecks.DeathObjectivesPreserveEncounterAndRankingBoundaries),
    ("Mode rules: card projection keeps source identity and mode-local names", ModeRuleSetChecks.CardProjectionKeepsSourceIdentityAndModeLocalNames),
    ("Generated equipment: transfer deck return simultaneous destruction and ending rewards", GeneratedEquipmentChecks.TransfersDeckReturnsAndSimultaneousDestructionUseOriginalEntities),
    ("Generated equipment: own departure authorization cold movement return", GeneratedEquipmentChecks.EquipmentDepartureAuthorizationRefillsAfterLossAndColdMovementChild),
    ("Generated equipment: complete current target selection and mandatory chains", GeneratedEquipmentChecks.FullCurrentTargetSelectionChainsEverySlashTarget),
    ("Generated equipment: cancelled Slash health cost original physical claim cold", GeneratedEquipmentChecks.CancelledSlashClaimUsesSharedPhysicalUseAndHealthReturn),
    ("Generated equipment: elemental Slash conversion composition and cold use", GeneratedEquipmentChecks.ElementalSlashConversionsComposeWithoutReusingTheSameInstance),
    ("Pu Yuan: three forge choices native placement and cold recovery", PuYuanChecks.ThreeResultsFreezeOffersAndResumePaidNativePlacement),
    ("Mode equipment: exact entity source lifetime", EquipmentContentChecks.PurchasedEquipmentLifetimeUsesExactEntitySource),
    ("Mode equipment: explicit match definitions and cold replay", EquipmentContentChecks.ExplicitMatchDefinitionsOverrideOnlyLegacyFallback),
    ("Equipment registration: frozen composition and fingerprint", EquipmentRegistrationChecks.FrozenCompositionAndCompleteFingerprint),
    ("Mode runtime: optional observers are not bound in other matches", MatchModeRuntimeChecks.ScopedObserversAreNotBoundInOtherMatches),
    ("Mode runtime: Wushuang owns optional progress isolation and cold recovery", WushuangModeChecks.OptionalFeatureOwnsMatchProgressAndRecovery),
    ("Mode feature factories: frozen registration and legacy hash", ModeFeatureFactoryChecks.ExplicitFactoriesFreezeMetadataAndPreserveContentHash),
    ("program rule observer registration preserves ordered recursive boundaries", ProgramRuleObserverChecks.RegistrationPreservesOrderReentrancyAndIsolation),
    ("program issued trigger decisions preserve ordered admission boundaries", ProgramIssuedTriggerChecks.OrderedDecisionsPreserveIssuedBoundary),
    ("Table order: moved participant ring preserves damage and judgment trigger priorities", TableOrderChecks.TriggerPrioritiesUseMovedParticipantOrder),
    ("Table order: native move changes distance cold replay and next normal turn", TableOrderChecks.NativeMoveChangesDistanceAndNextNormalTurn),
    ("program interaction AI preserves published choices and conditional policies", ProgramInteractionChecks.AiSelectionPreservesPublishedOrderAndConditionalPolicies),
    ("composed paid effects preserve native HP children draw facts and source leases", ProgramComposedConsumerChecks.PaidMingceWaitsForHpChildrenAndResumesOrdinaryEffects),
    ("step receipts distinguish delivery source-loss rights and original child return cold", ProgramStepReceiptChecks.DeliveredStepsRetainPaidReturnsWithoutRepeatingMovement),
    ("Classic Zhang He Qiaobian: relocates a non-equipment Gujing bone without revealing its face cold", ProgramStepReceiptChecks.QiaobianMovesNonEquipmentBoneAndKeepsItsFacePrivateCold),
    ("OL Han Fu Shuzi: relocates another source's concealed Gujing bone cold", ShuziBoneChecks.ShuziMovesOtherOwnersBonesWithoutRevealingTheirFacesCold),
    ("Mobile Mou Zhang He Qiaobian: relocates a hidden Gujing bone and grants the actual benefit cold", ProgramStepReceiptChecks.MouQiaobianMovesNonEquipmentBoneAndKeepsItsFacePrivateCold),
    ("Native discard invocation: paid Pang De source loss and owner death cold", ProgramStepReceiptChecks.NativeDiscardSignsOnlyPaidPangDeContinuationCold),
    ("actual basic-use history shares native names order and the completed turn boundary", ActualTurnBasicUseHistoryChecks.BasicPrefixRetainsNativeOrderNamesAndTurnEndBoundary),
    ("composed choices read expressions and resume original paid draw cursors", ProgramLifecycleChecks.ComposedChoicesReadExpressionsAndResumePaidDraws),
    ("Happy first draw preserves accepted Ren and decline across cold source loss", ProgramLifecycleChecks.HappyFirstDrawKeepsAcceptedPaymentAndDecline),
    ("composed Liangzhu records help at native draw return including replacement zero", ProgramLiangzhuCompositionChecks.HelpedIsRecordedAtNativeDrawReturnIncludingReplacementZero),
    ("Identity concealment: UndefinedHpRejectsNativeRecoveryAndMaxHpNumberCalculation", IdentityConcealmentChecks.UndefinedHpRejectsNativeRecoveryAndMaxHpNumberCalculation),
    ("Identity concealment: GameStartingHpLossAppearanceDoesNotOfferOffTurnGaoling", IdentityConcealmentChecks.GameStartingHpLossAppearanceDoesNotOfferOffTurnGaoling),
    ("Identity concealment: NativeGroupRecoveryAndSilverLionRemovalRejectUndefinedHp", IdentityConcealmentChecks.NativeGroupRecoveryAndSilverLionRemovalRejectUndefinedHp),
    ("Identity concealment: SetupEveryViewerHasUndefinedHpAndForeignTemplatePrivacy", IdentityConcealmentChecks.SetupEveryViewerHasUndefinedHpAndForeignTemplatePrivacy),
    ("Identity concealment: ActualOwnTurnAppearanceRestoresLordInitialBonusWithoutOffTurnGaoling", IdentityConcealmentChecks.ActualOwnTurnAppearanceRestoresLordInitialBonusWithoutOffTurnGaoling),
    ("Identity concealment: NativeSlashAppearanceGaolingRecoveryChildColdAndLaterDamage", IdentityConcealmentChecks.NativeSlashAppearanceGaolingRecoveryChildColdAndLaterDamage),
    ("Identity concealment: NativeProgramHpLossAndDamageReplacementRespectUndefinedHp", IdentityConcealmentChecks.NativeProgramHpLossAndDamageReplacementRespectUndefinedHp),
    ("Identity concealment: PaidGaolingRecoveryChildCanKillAppearingOwnerAndReturnOnce", IdentityConcealmentChecks.PaidGaolingRecoveryChildCanKillAppearingOwnerAndReturnOnce),
    ("Frozen hand roster: ActualFrozenRosterChooserOrderPrivacyAndMandatoryReward", FrozenHandRosterChecks.ActualFrozenRosterChooserOrderPrivacyAndMandatoryReward),
    ("Private whirl: PrivateFiveDepositsColdViewsAndResidualDrawCount", PrivateWhirlChecks.PrivateFiveDepositsColdViewsAndResidualDrawCount),
    ("Damage target budget: actual self source-less and two-point occurrences", DamageTargetBudgetChecks.ActualDamageOccurrencesSelfSourceLessAndTwoPoints),
    ("Damage zones and adjacent red target: each zone privacy once and turn expiry", DamageZoneAndAdjacentTargetChecks.ActualEachZonePrivateSelectionOnceAndTurnExpiry),
    ("Targeted trick hand HP: actual ending adjustment reward gift and cold", TargetedTrickHandHpChecks.ActualEndingDrawDiscardSelfAndOptionalGiftColdReturn),
    ("Phase start card control: payment privacy directed distance and actual expiry", PhaseStartCardControlChecks.MeibuPaymentPrivacyDirectedDistanceAndActualTurnExpiry),
    ("Card response completion cost: typed health kind actual recovery", CardResponseCompletionCostChecks.TypedHealthKindMatchesActualResponseCostRecovery),
    ("program runtime dying permissions preserve group order and per-match binding", ProgramRuntimeProofChecks.OrderedTypedAdmissionAndDyingGroups),
    ("program continuation registration preserves ordered typed returns", ProgramContinuationChecks.OrderedRegistrationPreservesReturnBoundaries),
    ("native return protocol preserves ordered preparation and isolation", ProgramNativeReturnChecks.OrderedNativeBoundariesPreservePreparationAndIsolation),
    ("program window returns preserve typed parent guards and registration", ProgramWindowReturnChecks.RegistrationAndTypedParentGuardsPreserveBoundaries),
    ("typed trigger window driver preserves candidate and closing boundaries", ProgramTriggerWindowDriverChecks.TypedWindowDriverPreservesCandidateAndClosingBoundaries),
    ("trigger window protocol preserves ordered skip and typed returns", TriggerWindowProtocolChecks.OrderedSkipAndTypedReturnsPreserveBoundaries),
    ("Observer subtree: exact paid edges, pending choice and once-only cold return", PairedHandRecastChecks.ObserverSubtreeRejectsUnrelatedEdgesAndResumesExactlyOnce),
    ("frame-owned choices preserve multi-step bindings privacy and replay", ProgramChoiceDraftChecks.MultiStepBindingsPrivacyAndReplay),
    ("Damage nature: fire chain normal thunder HP loss and cold replay", DamageNaturePreventionChecks.ActualFireAndChainPreventedNormalThunderAndHpLossPreserved),
    ("Actor hand limit penalty: real uses stack and change actual discard", ActorHandLimitPenaltyChecks.RealUsesStackAndChangeActualDiscard),
    ("Play phase temporary skills: independent sources share state and preserve permanent grants", PlayPhaseTemporarySkillChecks.MultiplePhaseGrantSourcesShareInstanceStateQuotaAndPreservePermanentSource),
    ("Last zone conversions: equipment Nullification Silver Lion and movement children", LastZoneConversionChecks.LastEquipmentNullificationOwnsSilverLionRecoveryAndMovementChildren),
    ("Card response completion: native Zhangba pair and cold return", CardResponseCompletionNativeChecks.NativeZhangbaDuelResponseCompletesTwoEntitiesOnceAndColdReturns),
    ("Native discard classification: exact paid producers exclude adjacent gain and cleanup", NativeDiscardClassificationChecks.ExactPaidProducersExcludeNeighborReasons),
    ("Phase name prediction: secret actual phase, escalating round cost and native settlement", PhaseNamePredictionChecks.SecretExactPhaseAndSettlement),
    ("Phase name prediction: lethal settlement cold return skips dead actor phases", PhaseNamePredictionChecks.LethalSettlementReturnsColdChildWithoutDeadActorPhases),
    ("Last damage source reciprocity: latest actual source, native HE payment and physical regrant memory", LastDamageSourceReciprocityChecks.LatestSourceAndPhysicalRegrantKeepExactNativeReciprocity),
    ("Unexpected Assault: opaque reveal native damage counterspell and conversion lifetime", UnexpectedAssaultChecks.OpaqueRevealDamageNullificationAndConversionLock),
    ("OL God Huang Zhong Shenyu: two damage-card uses reclaim the original blade without damage cold", OlShenHuangZhongShenyuDamageUseChecks.ReclaimsAfterTwoDamageCardUsesWithoutDamageCold),
    ("OL God Huang Zhong Shenyu: Red Blood Blade copies real Zhangba rather than its bone cold", RedBloodBladeBoneChecks.ShenyuCopiesEffectiveWeaponOnlyWhenReplacingCold),
    ("OL God Huang Zhong Huaren: inherits actual weapons and excludes concealed bone cold", RedBloodBladeBoneChecks.HuarenInheritsOnlyActualWeaponsCold),
    ("Activation-count awakening: actual refunded activations preparation quota and source loss", GameActivationAwakeningChecks.ActualRefundedActivationsQualifyPreparationOnceAndSurviveSourceLoss),
    ("Category discard refund: distinct payment phase refund and actual turn target ban", DrawDiscardCategoryRefundChecks.DistinctPaymentRefundsPhaseOnlyAndBansOriginalActualTurnTarget),
    ("Draw-funded distinct basic: qualification ledger and paid children", DrawFundedDistinctBasicUseChecks.QualificationLedgerAndPaidChildren),
    ("OL Zhou Chu Yilie: mixed Wooden Ox grain and hand payment cold", OlZhouChuWoodenOxConversionChecks.YilieUsesOneGrainAndOneHandCardOncePerRoundCold),
    ("Draw-funded distinct basic: native Dodge Dying and program returns", DrawFundedDistinctBasicResponseChecks.NativeDodgeDyingAndProgramReturns),
    ("Ending damage marker: frozen actual damage settles once", TurnEndDamageMarkerChecks.FrozenActualDamageAddsOnceAcrossChildrenAndColdReplay),
    ("Draw advice and designated extra target: frozen draw qualifications and HE payment", DrawAdviceAndDesignatedExtraTargetChecks.DrawAdviceFreezesBothQualificationsAfterRealDrawAndPaysHeOnce),
    ("Public pile cash out: damage points hand equipment and decline", PublicPileCashOutChecks.DamagePointsStoreHandOrEquipmentAndDeclineWithColdReturn),
    ("Actual target prompt retains the AI-owned attack", ActualUseTargetPauseChecks.PacedAiTargetPromptCommitsColdAndReturnsOnce),
    ("Initial hand modifiers: owner maximum HP controls the real deal and dynamic hand limit", InitialHandModifierChecks.ActualDealAndDynamicLimitPreserveRoleAndReplay),
    ("Virtual ordinary trick composition frozen branches and public AI", VirtualOrdinaryTrickCompositionChecks.FrozenBranchesAndParticipantResourcesAreValidated),
    ("Ending Pindian win loss tie actual virtual tricks and cold return", PhaseEndingVirtualTrickChecks.EndingPindianWinLossTieUseExactVirtualTricksAndColdReturn),
    ("Mobile Shi Yang Hong Jijian: one secret Slash chosen twice ties and damages both cold", MobileShiYangHongJijianChecks.OneSecretSlashChosenTwiceTiesAndDamagesBothCold),
    ("Actual turn use ordinal: frozen declaration order and true uses", ActualTurnUseOrdinalChecks.FrozenDeclarationOrderCountsOnlyActualUsesAndColdRestores),
    ("Slash use prefix: actor identity kind changes and exact journal cutoffs", SlashUsePrefixChecks.DeclarationPrefixesKeepActorAndKindCutoffs),
    ("Actual second use foreign grants share state and expire on end", ActualTurnTemporarySkillChecks.ActualSecondUseForeignGrantsShareStateAndExpireOnEnd),
    ("Actual legacy Wine synchronous HP and completion child return", ActualTurnLegacyAlcoholChecks.SynchronousLegacyWineWaitsForHpAndCompletionChildren),
    ("Actual hand gains and category gifts: ActualHandGainsPreserveBatchIdentityAndExcludeSelfRecursion", ActualHandGainAndCategoryGiftChecks.ActualHandGainsPreserveBatchIdentityAndExcludeSelfRecursion),
    ("skill program public pile preparation whole fill paid child", PublicPilePreparationChecks.WholePileFillRetainsPaidChild),
    ("Phase hand seizure: LihunRealCostFlipTakeAndFrozenHpReturnColdReplay", PhaseHandSeizureChecks.LihunRealCostFlipTakeAndFrozenHpReturnColdReplay),
    ("skill program activation BooleanState nested gates and current instance isolation", ProgramActivationBooleanStateChecks.NestedGatesUseTheCurrentOwnerSkillInstance),
    ("public equipment half count draw resumes once", EquipmentHalfDrawChecks.PublicEquipmentCountDrawsOnceAndResumes),
    ("Shanhe Li Ru no-cost trick or all-hand paid child", ShanheLiruSkillChecks.NoCostTrickOrWholeHandKeepsPaidMovementChild),
    ("Shanhe Li Ru chosen-start hand difference fire and two-round quota", ShanheLiruSkillChecks.StartingSeatDifferenceFireEmptyHandAndTwoRoundQuota),
    ("Ordinary SP Cai Wen Ji original Dying four suits private cost cold replay", DyingSuitsAndEndingHistoryChecks.ChenqingOriginalDyingFourSuitsPrivateCostAndColdReplay),
    ("Skill changes: opening damage dying upgrades replacements and cold", SkillChangeOpeningChecks.DamageAndDyingChangesBeforeFirstRoundCold),
    ("Skill changes: shared cap state grants and paid child cold", SkillChangeOpeningChecks.SharedCapStateAndAcquisitionAfterPaidChildCold),
    ("Phase hand extra turn native public declaration paid selected beneficiary", PhaseHandExtraTurnAiChecks.NativePublicDeclarationPaysAndExecutesSelectedBeneficiaryExtraTurn),
    ("Turn kind hand exemption survives source suppression actual turn expiry", TurnHandLimitKindExemptionChecks.IssuedKindPolicySurvivesSourceSuppressionUntilActualTurnEnd),
    ("Recovery replacement paid Qixi stops after observer victory", RecoveryPaidWinnerChecks.SilverLionPaidQixiStopsAfterObserverVictory),
    ("program conversion polarity shared state and replay", ProgramConversionPolarityChecks.SharedStateAndReplay),
    ("Recorded suit Slash: recording reveal damage cold replay", RecordedSuitSlashChecks.RecordingRevealDamageAndReplay),

    ("after turn ended return movement prelude ordering", AfterTurnEndedChecks.ReturnMovementPreludeBeforeWindow),
    ("committed events see the accepted command", EngineFaultChecks.CommittedObserversSeeTheAcceptedCommand),
    ("command projection preparation failure preserves prior commit", CommandSessionChecks.ProjectionFailurePreservesPriorCommit),
    ("command delivery failure preserves visible commit", CommandSessionChecks.DeliveryFailurePreservesVisibleCommit),
    ("command observer exception preserves commit and result", CommandSessionChecks.ObserverExceptionPreservesCommitAndResult),
    ("prepared snapshot rejects observer collection mutation", CommandSessionChecks.ObserverMutationCannotChangePreparedSnapshot),
    ("committed event collections reject observer mutation", CommandSessionChecks.EventCollectionObserversCannotRewriteCommittedHistory),
    ("round-start programs include foreign owners and cold returns", RoundStartingParticipantChecks.ForeignOwnerReceivesRoundStartAndColdReturns),
    ("OL Chen Deng Fengji: two paid Slashes in the foreign-started round", RoundStartingParticipantChecks.FengjiAdmitsTwoPhysicalSlashesInTheSameRound),
    ("selected gift continues after recipient death", CardMovementProgramChecks.SelectedGiftContinuesAfterRecipientDeathAndReplays),
    ("internal failure stops the session and preserves its trusted prefix", EngineFaultChecks.InternalFailureStopsTheSessionAndPreservesTheLastPrefix),
    ("commands share prepared projection across result and reentry", PreparedCommandProjectionChecks.PublishedResultAndReentrantRejectionSharePreparedView),
    ("long-hand action queries retain exact Spear materials across growing history", LongHandActionQueryChecks.SpearQueriesIgnoreUnrelatedHistoryAndRefreshMaterials),
    ("Zhangba materials: ordered pairs freeze at query time and refresh", ZhangbaMaterialQueryChecks.OrderedPairsFreezeMaterialsAtQueryTimeAndRefreshNextRead),
    ("Card-use bans: complete keys and isolated action-query scopes", CardUseBanQueryCacheChecks.CompleteKeysStayWithinTheirOwningReadOnlyQuery),
    ("Native Slash quota: ordinary and issued allowances retain outer guards", NativeSlashQuotaChecks.OrdinaryAndIssuedAllowancesKeepNativeGuards),
    ("declaration payment lookups preserve exact receipt precedence", DeclarationPaymentLookupChecks.ReverseLookupsPreserveOriginalReceiptPrecedence),
    ("ordinary card snapshot reuse preserves appearance privacy and replay", SnapshotProjectionReuseChecks.OrdinaryCardReusePreservesAppearancePrivacyAndReplay),
    ("program state projection preserves empty and live policy JSON", ProgramStateProjectionChecks.EmptyAndLivePoliciesMatchOriginalSnapshotJson),
    ("active effect snapshots preserve real duration ownership freezing and replay", ActivePlayerEffectChecks.LiveDurationOwnershipAndFreezing),
    ("public pile projection preserves empty and live queries", PublicPileProjectionChecks.EmptyAndLiveSourcesPreserveOriginalQueriesAndFreeze),
    ("response use completion Dodge timing parent and replay", ResponseUseCompletionChecks.DodgeCompletesAfterCostAndResumesSlashOnce),
    ("response use completion counterspell chain and replay", ResponseUseCompletionChecks.CounterspellCompletesAfterCostAndResumesChainOnce),
    ("response use completion counterspell dying rescue exact parent", ResponseUseCompletionChecks.CounterspellCompletionDyingRescueRetainsExactParent),
    ("response use completion Dodge dying rescue exact parent", ResponseUseCompletionChecks.DodgeCompletionDyingRescueRetainsExactParent),
    ("response use completion excludes group response and wrong loader window", ResponseUseCompletionChecks.GroupDodgeStaysResponseOnlyAndLoaderRejectsWrongWindow),
    ("shared post-event recipient batch counts and reason filters", SharedPostEventChecks.TransferFiltersAndBatchCountsUseTheRecipient),
    ("shared use lifecycle nests rescue inside a suspended card window", CardUseLifecycleChecks.NestedRescueRetainsTheOuterUseWindow),
    ("Taoluan AI uses public ally inference and private gift choices", TaoluanCooperationAiChecks.PublicInferenceAndPrivateGiftChoices),
    ("Program trigger resource contracts", ProgramTriggerResourceChecks.TriggerWindowAndFrozenSuitContracts),
    ("turn-ending Xiaoguo Tianxiang game over stops later observers", TurnEndingGameOverChecks.XiaoguoTianxiangVictoryStopsLaterObservers),
    ("Zhang Xiu Xiongluan abolishes areas and blocks hand without armor bypass", ResponseAndSkillSuppressionChecks.XiongluanBlocksHandButDoesNotIgnoreArmor),
    ("phase exchange mixed zones atomicity and replay", ProgramActivationLimitChecks.MixedZonesAtomicityAndReplay),
    ("owned-card set private draft movement and replay", ProgramOwnedCardsChecks.PrivateDraftBatchMovementAndReplay),
    ("owned-card selection bounds remain private and replay", ProgramOwnedCardsChecks.VariableBoundsStayPrivateAndReplay),
    ("owned-card set shortfall empty sources and invalidation", ProgramOwnedCardsChecks.ShortfallEmptyAndInvalidatedDraft),
    ("Program choice definitions validate choices, payments and presentation hashes", ProgramChoiceChecks.DefinitionsValidateChoicesPaymentsAndPresentationHash),
    ("completed Slash program window follows finished card use and replays", CardUseCompletedChecks.FinishedSlashOpensReplayableProgramWindow),
    ("card-action judgment windows resume and replay", ProgramCardJudgmentWindowChecks.AllCardActionWindowsStartPublicJudgmentsAndReplay),
    ("composition kernel resource graph safety", ProgramCompositionDefinitionChecks.ResourceGraphsRejectAliasingLeaksAndMissingInputs),
    ("composition kernel malformed nodes", ProgramCompositionDefinitionChecks.MalformedNodesFailBeforeExecution),
    ("composition kernel boundary capabilities", ProgramCompositionContextChecks.SharedWindowsAcceptCommonNodesAndRejectMissingContexts),
    ("composition kernel target-set consumption", ProgramCompositionContextChecks.TargetSetIsConsumedOnce),
    ("execution plans freeze instructions and reject ambiguous bindings", ProgramExecutionPlanChecks.PlansFreezeInstructionsAndRejectAmbiguousBindings),
    ("rule query reduction is input-order independent", RuleQueryReducerChecks.IsIndependentOfInputOrderAndRejectsOnlyWinningSetConflicts),
    ("rule query final mode adjustment preserves frozen provenance", RuleQueryReducerChecks.FinalModeAdjustmentPreservesFrozenProvenance),
    ("rule query reduction rejects invalid mutable inputs", RuleQueryReducerChecks.RejectsInvalidInputsAndFreezesOutput),
    ("rule query distance runs both directions before clamping", RuleQueryReducerChecks.DirectionalDistanceRunsBothStagesBeforeClamping),
    ("rule query actual-round use distance requires captured outgoing count", RuleQueryReducerChecks.ActualRoundUseDistanceRequiresCapturedCountAndOutgoingAddition),
    ("character skills retain separate sources and stable ownership", CharacterSkillSetChecks.GrantsRetainSourcesAndStableOwnership),
    ("skill availability separates possession from effective sources", CharacterSkillSetChecks.AvailabilitySeparatesPossessionFromEffectiveSources),
    ("Conditional skill grants: sources instances usage and cold", ConditionalSkillGrantChecks.ConditionalGrantsKeepInstancesAndIndependentSourcesThroughCommandBoundaries),
    ("Conditional skill grants: HP authority equipment and public piles cold", ConditionalSkillGrantChecks.ConditionalGrantFactsReadEquipmentPilesAndHpAuthority),
    ("OL Bu Zhi Dingpan: two living Rebels fund two native equipment choices cold", OlBuZhiDingpanRoleQuotaChecks.TwoLivingRebelsFundTwoNativeEquipmentChoicesCold),
    ("Mou Hu Che Er: accepted debt later equipment source loss and exact expiry cold", MouHuCheErChecks.AcceptedDebtSuppressesLaterEquipmentUntilItsExactTurnEndCold),
    ("Mou Kongwu: disabled armor still occupies Yizhong slot cold", MouKongwuYizhongArmorOccupancyChecks.DisabledArmorStillOccupiesYizhongSlotCold),
    ("Skill state: ownership choices instances and expiry cold", SkillStateChecks.StateChangesPreserveOwnershipChoicesInstancesAndExpiryCold),
    ("Skill state events: native turn and dying declarations cold", SkillStateEventChecks.NativeTurnAndDyingDeclarationsFollowOriginalWindowsCold),
    ("Physical card marks: opening bindings zones and cold", CardEntityMarkChecks.OpeningMarksBindingsAndZoneCountsKeepTheirPhysicalIdentityCold),
    ("Physical card marks: issued source loss and death cold", CardEntityMarkChecks.IssuedOpeningMarksOutliveSourceLossAndOwnerDeathCold),
    ("Le Zou Shi: permanent marks Huoxin admission movement cold", LeZouShiChecks.PermanentMarksPreserveHuoxinAdmissionAndMovementCold),
    ("character skills reject conflicting grants without partial state", CharacterSkillSetChecks.InvalidGrantsAndConflictsLeaveStateUnchanged),
    ("current turn nonlocked suppression host lifecycle audit", CurrentTurnSkillSuppressionChecks.HostLifecycleQualificationAudit),
    ("program card legality preserves ordered stages and live queries", ProgramCardLegalityChecks.OrderedStagesAndLiveQueries),
    ("program legality adapters preserve eager validation and match-local invocation", ProgramLegalityAdapterChecks.EagerValidationAndMatchLocalInvocation),
    ("program card-use payments preserve ordered proofs and match isolation", ProgramCardUsePaymentChecks.OrderedPaymentProofsAndMatchIsolation),
    ("program damage hooks preserve actual order side effects and short circuits", ProgramDamageHookChecks.ActualDamagePhasesKeepOrderAndShortCircuit),
    ("module distance rules preserve ordered arithmetic and native query boundaries", ProgramDistanceRuleChecks.OrderedArithmeticAndNativeDistanceQueries),
    ("Le Cai Wen Ji Shuangjia: marked equipment contributes only while owned cold", LeCaiWenJiShuangjiaDistanceOwnerChecks.MarkedEquipmentContributesOnlyWhileOwnedCold),
    ("program target rules preserve ordered boundaries and live queries", ProgramTargetRuleChecks.OrderedBoundariesAndLiveQueries),
    ("program target windows preserve ordered subscriptions and exact target identity", ProgramTargetWindowProtocolChecks.OrderedWindowSubscriptionsAndExactTargetIdentity),
    ("program view contributors preserve ordered visibility and Processing privacy", ProgramViewContributorChecks.OrderedVisibilityContributionsAndProcessingPrivacy),
    ("module operation continuation preserves dead-target receipt and host boundaries", ProgramModuleContractChecks.DeadTargetPolicyKeepsReceiptAndHostBoundaries),
    ("skill executor resumes child resolution without repeating paid effects", SkillProgramExecutorChecks.SuspendedChildResumesWithoutRepeatingPaidEffect),
    ("skill executor separates owner-death and lost-skill continuation rights", SkillProgramExecutorChecks.ContinuationPermissionsKeepDeathAndSkillLossSeparate),
    ("skill executor preserves continuation metadata and immutable definition checks", SkillProgramExecutorChecks.ContinuationMetadataAndDefinitionValidationRemainAuthoritative),
    ("skill executor keeps lost-skill continuation behind its paid child", SkillProgramExecutorChecks.SourceLossContinuationWaitsForPaidChildExactlyOnce),
    ("skill executor cancels remaining effects after an invalid selected cost", SkillProgramExecutorChecks.InvalidSelectedCostCancelsRemainingEffectsAtomically),
    ("skill executor rejects changed programs and missing or duplicate handlers", SkillProgramExecutorChecks.RejectsChangedProgramsUnknownHandlersAndDuplicates),
    ("active Program contracts reject invalid selections and preserve target order", SkillProgramExecutorChecks.ActiveActivationContractsRejectInvalidDefinitionsAndPreserveOrder),
    ("card subset selector enumerates every legal subset once", CardSubsetSelectorChecks.EnumeratesEveryLegalSubsetExactlyOnce),
    ("card subset selector rejects oversized sources and freezes choices", CardSubsetSelectorChecks.RejectsOversizedOrAmbiguousSourcesAndFreezesChoices),
    ("lifecycle programs reject live card bindings across inserted phases", ProgramLifecycleChecks.RejectsCardBindingsAcrossDetachedPhaseBoundary),
    ("lifecycle programs cancel missing conditional bindings without leaks", ProgramLifecycleChecks.MissingConditionalBindingsCancelWithoutLeakingCards),
    ("cancelled lifecycle programs preserve parent attack cards", ProgramLifecycleChecks.CancelledDamageProgramsDoNotCleanupParentAttackCards),
    ("card movement programs compose atomic per-card and per-batch triggers with replay", CardMovementProgramChecks.AtomicBatchRunsPerCardAndPerBatchAndReplays),
    ("nested card movement batches retain immediate parent identity", CardMovementProgramChecks.NestedBatchesRetainImmediateParentIdentity),
    ("damage programs claim select gift draw and replay through generic choices", DamageProgramChecks.GenericDamageChoicesClaimSelectGiftDrawAndReplay),
    ("damage cursor typed observers require frozen candidate and parent chain", DamageCursorProjectionChecks.TypedObserversRequireExactFrozenCandidateAndParentChain),
    ("schema-19 additive draw adjustments, explicit draws and damage grants compose and replay", DrawPhaseCompositionChecks.AdditiveAdjustmentDrawAndDamageGrantComposeAndReplay),
    ("schema-19 reveal partitions, recovery and explicit draws conserve cards and replay", DrawPhaseCompositionChecks.RevealPartitionRecoveryAndExtraDrawConserveCardsAndReplay),
    ("schema-19 draw-phase validation rejects unsafe data-flow graphs", DrawPhaseCompositionChecks.ValidatorRejectsUnsafeGraphs),
    ("schema-20 turn policies are typed idempotent and expire together", DrawPolicyProgramChecks.TurnPoliciesAreTypedIdempotentAndExpireTogether),
    ("structured skill metadata normalizes explicitly and fingerprints content", SkillMetadataChecks.TagsNormalizeAndFingerprint),
    ("printed Lord skills follow identity and rules 96 replay ownership boundaries", SkillOwnershipChecks.PrintedLordSkillsFollowIdentityAndReplayBoundary),
    ("skill program v2 trigger definitions validate and freeze", SkillProgramTriggerDefinitionChecks.Run),
    ("skill program card triggers require exact conversion sources and replay", SkillProgramCardTriggerChecks.Run),
    ("skill program multi-target triggers wait for every Liuli redirection", SkillProgramTargetOrderChecks.Run),
    ("Happy Qiao Shutu: paid classic Liuli redirects original native Slash cold", HappyQiaoShutuLiuliChecks.PaidLiuliRedirectReturnsOriginalShutuSlashCold),
    ("skill program final judgment triggers resume recovery, drawing and replay", SkillProgramJudgmentTriggerChecks.WindowAndReplay),
    ("skill program judgment replacement commits both old-card destinations and replays", SkillProgramJudgmentReplacementChecks.WindowDestinationsAndReplay),
    ("Mobile Wang Yi Zhenlie: blind retrial recycles only after acceptance cold", MobileWangYiRetrialCandidateChecks.EmptyDrawPileOffersBlindRetrialAndPaysRecycledCardCold),
    ("Anniversary Jie Wang Yi: shared Zhenlie and both actual Ending Miji paths cold", AnniversaryJieWangYiChecks.PaidSlashAndEarnedEndingKeepTheSameSharedRulesCold),
    ("Anniversary Jie Wang Yi: paid Zhenlie protects only its original ordinary Trick target cold", AnniversaryJieWangYiChecks.OrdinaryTrickIsNullifiedOnlyForThePaidTargetCold),
    ("Anniversary Jie Wang Yi: Niluan earns Miji in the already-open actual Ending cold", AnniversaryJieWangYiChecks.EndingSlashEarnsMijiInTheAlreadyOpenEndingCold),
    ("skill program judgment damage resumes through dying, death and replay", SkillProgramJudgmentDamageChecks.TargetDamageDyingAndReplay),
    ("skill program direct Dodge and Lightning judgments resume and replay", SkillProgramStartedJudgmentChecks.DirectDodgeAndLightningReplay),
    ("program judgment: finalized suit survives loss of Hongyan cold", ProgramJudgmentFrozenSuitChecks.FinalizedSuitSurvivesLossOfHongyanCold),
    ("skill program contributions bind owner filters, phase ledger and replay", SkillProgramContributionChecks.CrossOwnerFiltersLedgerAndReplay),
    ("skill program selected judgment subjects damage and replay", SkillProgramSelectedJudgmentChecks.SelectedSubjectDamageAndReplay),
    ("schema-46 viewAs source zones validate and isolate hand from equipment", SkillProgramViewAsZoneChecks.DefinitionAndZoneIsolation),
    ("mandatory card identity suppresses native use, ignores Slash distance and replays", SkillProgramCardIdentityChecks.MandatoryIdentityDistanceAndReplay),
    ("turn card-use effects union order consume and expire by action semantics", CardUseModuleEffectChecks.TurnStateUsesActionSemanticsStableOrderAndExpiration),
    ("active programs suspend into Pindian and branch from the frozen result", PindianModuleChecks.ActiveProgramPindianSuspendsConditionsAndReplays),
    ("mobile Lieren exchanges the original tied Pindian cards and resumes", MobileLierenChecks.TiedPindianExchangesOriginalCardsAndResumes),
    ("Boundary Zhu Rong Lieren: direct damage opens original Pindian cold", MobileLierenChecks.DirectDamageOpensOriginalPindianCold),
    ("Mobile Xuanfeng: equipment loss offers only available branches cold", MobileXuanfengRequiredTargetChecks.EquipmentLossOffersOnlyAvailableBranchesCold),
    ("Mobile Xuanfeng: actual discard moves a concealed Gujing bone cold", XuanfengBoneChecks.XuanfengMovesOtherOwnersBoneAfterActualDiscardCold),
    ("OL Wei Guan Zhongyun: hand loss offers equipment-only discard target", OlZhongyunRequiredTargetChecks.HandLossKeepsEquipmentOnlyDiscardOption),
    ("program pindian runtime preserves native sources and exact phase frames", ProgramPindianRuntimeChecks.NativeEntryPreservesEventSourcesAndExactPhaseFrames),
    ("foreign turn contest preserves original result paid child and typed Slash return cold", ForeignTurnContestRuntimeChecks.OriginalResultPaidChildAndTypedSlashReturnStayExactCold),
    ("program random acquisition preserves shared generator and ordered physical areas", ProgramRandomCardAcquisitionChecks.SharedRandomOwnerAndOrderedPhysicalAcquisitions),
    ("Physical card draws: shared owners selection actual gains and recycling order", PhysicalCardDrawRuntimeChecks.SharedOwnersPreserveSelectionActualGainsAndRecyclingOrder),
    ("actual phase queries preserve journal order and action-scope null cache", ActualDiscardRecoveryPhaseRuntimeChecks.OriginalJournalAndActionScopesPreserveLatestPhaseAndCachedNull),
    ("Private reserve: ending skill order payments expiry and replay", PrivateReserveOrderChecks.EndSkillsChooseOrderPayOnceAndReplay),
    ("Anniversary Bai Ling Yun Linghui: unissued Slash returns to the original private reserve cold", AnniversaryBaiLingYunLinghuiReservationChecks.UnissuedSlashReturnsToThePrivateReserveCold),
    ("turn-ending boundary orders Jushou Jujian Biyue and replays", TurnEndingBoundaryChecks.OrdersJushouJujianBiyueAndReplays),
    ("public Nightmare markers count each Wuhun damage point before dying and replay", PublicMarkerChecks.WuhunDamageOrderAndReplay),
    ("Xingshang claims nested direct death cleanup cards and replays", PublicMarkerChecks.XingshangClaimsNestedDeathCleanupAndReplay),
    ("OL He Jin Yanhuo: keeps death count after Yunjiu gift cold", OlHeJinYanhuoDeathGiftChecks.YanhuoKeepsDeathCountAfterYunjiuGiftCold),
    ("recast is an independent validated card movement and replays exactly", RecastChecks.CommandAndReplay),
    ("viewer snapshot hides private roles and hands", SnapshotHidesSecrets),
    ("OL Jiang Gan Daoshu: settles hidden paid gain before guess outcomes cold", OlJiangGanDaoshuHiddenGainChecks.WrongGuessWaitsForActualGainBeforeShowingHandCold),
    ("viewer snapshot hides seed and other players' decisions", SnapshotHidesEngineSecrets),
    ("viewer cannot mutate the engine pending decision", SnapshotDecisionIsDefensive),
    ("commands publish a revision and reject stale input atomically", CommandRevisionBoundary),
    ("play commands use one exact published card and target choice", CommandPlayUsesExactChoice),
    ("prompt answers validate prompt, choice, actor and revision", CommandPromptAnswerBoundary),
    ("command reentry is a typed rejection", CommandReentryIsTyped),
    ("winner rules cover all three camps", WinnerRules),
    ("manual discards reject invalid subsets without mutation", ManualDiscardChecks.Rejections),
    ("OL Xunxian gives the settled card once after restoring the recipient choice", OlXunxianChecks.SettledEntityIsGivenOnceAfterChoiceRestore),
    ("manual discard checkpoints and commands replay exactly", ManualDiscardChecks.Replay),
    ("manual discards accept partial payments and restore the remaining quota", ManualDiscardChecks.PartialPaymentsRestoreRemainingQuota),
    ("manual discards preserve doubled quota across partial payments cold", ShanheHuangkongChecks.PartialDiscardKeepsFrozenDoubledQuotaCold),
    ("standard deck content is deterministic and balanced", StandardDeckContent),
    ("standard package builds an immutable isolated registry", StandardContentRegistryBuilds),
    ("skill program loader separates canonical gameplay from presentation", SkillProgramChecks.LoaderCanonicalizationAndPresentationIsolation),
    ("skill program loader rejects malformed and unsupported definitions", SkillProgramChecks.LoaderRejectsMalformedUnsupportedDefinitions),
    ("program expression conditions validate types and use three-valued reads", ProgramExpressionChecks.LoaderAndEvaluation),
    ("program expression conditions gate mobile Fuli's flip on unique highest HP", ProgramExpressionChecks.FuliFlipsOnlyAsUniqueHighestHp),
    ("mobile Dangxian gains one discarded Slash before the extra Play phase and cold-restores its movement child", MobileDangxianChecks.GainAndExtraPlaySurviveColdRestore),
    ("Anniversary Jie Liao Hua: Fuli makes only the extra Play payment optional cold", AnniversaryJieLiaoHuaChecks.FuliMakesOnlyTheExtraPlayPaymentOptionalCold),
    ("Anniversary Jie Liao Hua: mandatory Dangxian resumes after Fuli without a second payment cold", AnniversaryJieLiaoHuaChecks.MandatoryDangxianResumesAfterFuliWithoutRepayingCold),
    ("program expression conditions skip target prompts and resume conditional selection", ProgramLifecycleChecks.ConditionalTargetSetsSkipPromptsAndResume),
    ("program amount expression: loader hash typed facts and AI", ProgramAmountExpressionChecks.LoaderHashAndTypedEvaluation),
    ("program amount expression: live quantities unknown negative and native health", ProgramAmountExpressionChecks.LiveAmountsSkipUnknownAndApplyHealth),
    ("program amount expression: paid draw child changes hand and cold return once", ProgramAmountExpressionChecks.PaidDrawChildrenResumeColdWithoutReevaluation),
    ("program amount expression: paid health children change facts and cold return once", ProgramAmountExpressionChecks.PaidHealthChildrenResumeColdWithoutReevaluation),
    ("program amount expression: independent HP query keeps original pool and cold return once", CardGame.Core.Tests.HappyShenDaXiaoQiaoChecks.ExpressionQuantitySelectsItsOriginalHealthPoolAndReturnsColdOnce),
    ("program amount expression: captured numbers and empty result bindings stay cold", ProgramAmountExpressionChecks.CapturedNumbersAndZeroCardBindingsRemainAvailableAndCold),
    ("program amount expression: AI cancellation preserves prefix and skips later benefits", ProgramAmountExpressionChecks.AiCancellationPreservesPaidPrefixAndSkipFallback),
    ("frozen expression facts: real recovery draw children and cold comparison", FrozenFactionExpressionChecks.FrozenRecoveryFactsSurviveRealChildrenAndColdReturn),
    ("public pile bindings: selected source frozen suits and paid children cold", BoundPublicPileDistributionChecks.SelectedSourceFrozenSuitsAndPaidChildrenReplayExactly),
    ("configured active sequences reject forged input and replay exact moves", SkillProgramChecks.ConfiguredActiveSequenceIsAtomicAndReplayable),
    ("program gameplay hashes control checkpoint compatibility independently of presentation", SkillProgramChecks.ProgramHashControlsCheckpointCompatibility),
    ("Built-in rules: versionless and external forms preserve all content hashes", BuiltinSkillProgramFormatChecks.EmbeddedAndExternalFormsPreserveAllContentHashes),
    ("program dying checkpoints cancel a selected card spent on rescue", SkillProgramChecks.ProgramPausedDyingAndConsumedSelection),
    ("physical deck recipes preserve exact suit, rank and content hashing", PhysicalDeckRecipeChecks.ExactSuitRankValidationAndHashing),
    ("classic identity applies base HP, multiple skills and legacy replay boundaries", ClassicGeneralChecks.SetupHealthAndReplay),
    ("classic Borrowed Sword transfers weapons or nests a real Slash and replays", BorrowedSwordChecks.TransferSlashAndReplay),
    ("classic Borrowed Sword: Gujing redirect reports actual recipient cold", BorrowedSwordRedirectChecks.GujingRedirectDoesNotPublishWeaponDeliveryCold),
    ("classic Stone Axe pays an exact two-card cost and resumes Slash damage", StoneAxeChecks.ExactCostDamageAndReplay),
    ("classic Qinglong opens a same-target follow-up Slash and replays", QinglongCrescentBladeChecks.SameTargetFollowupAndReplay),
    ("classic Ice Sword sequentially discards target cards and prevents Slash damage", IceSwordChecks.SequentialDiscardPreventsDamageAndReplays),
    ("classic Ice Sword: protected remaining hand ends paid prevention cold", IceSwordChecks.ProtectedHandAfterOneEquipmentDiscardFinishesNativePreventionCold),
    ("classic Pang De discards an opaque hand card or public equipment through Mengjin", MengjinChecks.HiddenHandPublicEquipmentChoiceAndReplay),
    ("classic Zhuque Fan converts ordinary Slash to Fire Slash and preserves owner choice", ZhuqueFanChecks.FireConversionChainFactionSlashAndLegacyBoundary),
    ("classic Silver Lion caps damage and recovers after leaving equipment", SilverLionChecks.DamageCapRemovalRecoveryAndLegacyBoundary),
    ("classic Wooden Ox stores private playable grain and replays", WoodenOxChecks.StoresPrivatePlayableGrainAndReplays),
    ("classic Wooden Ox rejects sealed treasure slot before storage cold", WoodenOxChecks.RejectsSealedTreasureSlotBeforeStorageCold),
    ("Mobile Boundary Wu Guo Tai Ganlu: loaded Ox carries grain once with Ox bone cold", WoodenOxExchangeChecks.GanluCarriesLoadedOxGrainOnceDespiteOxBoneCold),
    ("Boundary Cao Ren Jiewei: moves loaded Wooden Ox and private grain cold", WoodenOxChecks.JieweiTransfersLoadedOxCold),
    ("Boundary Cao Ren Jiewei: relocates another source's concealed Gujing bone cold", JieweiBoneChecks.JieweiMovesOtherOwnersBoneWithoutRevealingItsFaceCold),
    ("Mobile Mou Huang Yueying Qicai: replaces a concealed Gujing Armor bone cold", QicaiBoneChecks.QicaiReplacesBoneInItsActualArmorSlotCold),
    ("OL and Boundary Mobile Cai Furen Qieting: move a concealed Gujing Armor bone cold", QietingBoneChecks.QietingMovesHiddenBonesWithEditionSlotRulesCold),
    ("OL Boundary Cai Furen Qieting: moves a concealed Armor bone and draws once cold", QietingBoneChecks.BoundaryQietingMovesHiddenBoneAndDrawsOnceCold),
    ("OL Boundary Cai Furen Qieting: draws then replaces its own Armor bone cold", QietingBoneChecks.BoundaryQietingDrawsThenReplacesOwnHiddenBoneCold),
    ("classic FactionSlash privately supplies Duel and Barbarian Slash responses and replays", ClassicGeneralChecks.FormalFactionSlashResponseFlow),
    ("content registry rejects duplicate ids and bad references", ContentRegistryValidation),
    ("interactive setup exposes private deterministic general choices", InteractiveSetupPipeline),
    ("Opening customization: private roster and initial hand rerolls replay", OpeningCustomizationChecks.PrivateRosterAndOpeningHandReplay),
    ("Opening customization: public Lord then nonzero human and private AI", OpeningCustomizationChecks.NonLordSelectsAfterPublicLordBeforePrivateAi),
    ("Opening customization: nonzero team and national human before private AI", OpeningCustomizationChecks.TeamAndNationalHumanChooseBeforePrivateAi),
    ("identity dual generals preserve selection health privacy skills and replay", IdentityDualGeneralChecks.SelectionHealthPrivacyAndReplay),
    ("identity role general candidates freeze private choices and replay", IdentitySetupChecks.RoleCandidatesPrivacyAndReplay),
    ("identity general variants keep candidate families private and replay exact editions", IdentitySetupChecks.GeneralVariantsPrivacyAndReplay),
    ("identity draft preserves fixed fair private families restricted AI swaps and exact replay", WeightedGeneralDraftChecks.PrivacyDiversityAndReplay),
    ("identity draft AI matches public Lord defenses roles and faction cooperation", GeneralDraftAiChecks.MatchupsAndPrivacy),
    ("recorded general selection preserves scoring and strict fingerprints", RecordedGeneralSelectionChecks.RecordedScoringAndFingerprintsRemainStrict),
    ("identity draft separates five and eight player exact edition selection rosters", IdentityGeneralPoolChecks.ModePoolsAndSelectionBoundaries),
    ("Custom generals: visual compiler immutable extension and validation", CustomGeneralContentChecks.CompilerFreezesValidatesAndExtendsExistingContent),
    ("Custom generals: native active triggered effects and paid child cold replay", CustomGeneralContentChecks.ExistingSkillAndVisualProgramsUseNativeChildrenAndColdReplay),
    ("general rules deduplication removes redundant definitions and keeps distinct rules", IdentityGeneralPoolChecks.EquivalentRulesUseOneRosterEntry),
    ("identity draft keeps excluded editions in native avatar libraries and freezes eligibility", IdentityGeneralPoolChecks.ExcludedEditionsRemainRealAvatarsAndMetadataIsFrozen),
    ("identity Rebel kill reward draws exactly three cards and replays once", IdentitySetupChecks.RebelKillDrawsThree),
    ("AI support draw accepts optional empty target sets", TacticalAiChecks.SupportDrawAllowsPublishedEmptyTargetSets),
    ("Identity belief AI: public quotas and directed evidence", IdentityBeliefAiChecks.PublicCompositionAndDirectedEvidenceConditionJointBeliefs),
    ("Identity belief AI: revealed roles and uncertain endgame", IdentityBeliefAiChecks.PublicRoleRevelationRevisesEvidenceWithoutInventingEndgameRoles),
    ("Identity belief AI: reversible evidence and fallback", IdentityBeliefAiChecks.EvidenceCanReverseAndMissingCompositionRemainsUncertain),
    ("Identity belief AI: real snapshots publish public composition", IdentityBeliefAiChecks.NativeSnapshotsPublishOnlyPublicCompositionAndViewerRoles),
    ("Identity belief AI: participant fork preserves independent observations", IdentityBeliefAiChecks.DetachedParticipantBeliefsPreserveHistoryWithoutSharingObservations),
    ("Identity strategy AI: Rebels concentrate on Lord", IdentityStrategyAiChecks.RebelsConcentrateOnLordWithoutRevivingBlockedAttacks),
    ("Identity strategy AI: Lord safety and Loyalist rescue reserve", IdentityStrategyAiChecks.LordSafetyAndLoyalistRescueReserve),
    ("Identity strategy AI: Renegade balances camps and final duel", IdentityStrategyAiChecks.RenegadeBalancesPublicCampsAndTransitionsToFinalDuel),
    ("Identity strategy AI: rescue beliefs and weaker camp", IdentityStrategyAiChecks.RescueBeliefsProtectLordAndPreserveWeakSide),
    ("Identity strategy AI: public views and other modes", IdentityStrategyAiChecks.IdentityObjectivesKeepPublicInputsAndOtherModesStable),
    ("Identity strategy AI: nullification and rescue share camp objectives", IdentityStrategyAiChecks.IdentityNullificationAndRescueMatchCampObjectives),
    ("Rebel pressure AI: objective exposure preserves attack value and safety", RebelStrategyAiChecks.PressureDiscountsOnlyNewObjectiveAndKeepsRealDamageSafety),
    ("Rebel coordination AI: uncertain neighbour evidence and Lord pressure", RebelStrategyAiChecks.CoordinationWaitsForEvidenceWithoutSuppressingLordOrKnownEnemies),
    ("Tactical planning AI: defense removal before a published Slash", ShortPlanningAiChecks.RemovesDefenseBeforeAvailableSlashAndKeepsLegacyPriority),
    ("Tactical planning AI: select fire and red Slash against public armor", ShortPlanningAiChecks.SelectsFireAndRedSlashAgainstPublicArmor),
    ("Tactical planning AI: independent legal materials and immutable views", ShortPlanningAiChecks.OnlyPlansIndependentPublishedAttacksAndNeverMutatesInput),
    ("Tactical planning AI: reserve rescue and skill response materials", SkillAwareCardValueChecks.ReservesLastRescueAndSkillResponseMaterials),
    ("Tactical planning AI: spare responses and constrained skill payments", SkillAwareCardValueChecks.PricesSpareResponsesAndKeepsSelectionConstraints),
    ("Tactical planning AI: wine uses final attack score", TacticalPlanningIntegrationChecks.WineUsesFinalAttackScoreAndKeepsHistoricalPolicy),
    ("Tactical planning AI: native Liubing traits pure and cold", TacticalPlanningIntegrationChecks.NativeLiubingTraitsArePureAndOverridePrintedSlashColor),
    ("Tactical planning AI: native Yuanchou traits preserve visibility", TacticalPlanningIntegrationChecks.NativeYuanchouTraitsRespectOwnerAndTargetVisibility),
    ("Ganglie source guard: source-less Lightning keeps judgment and cold", SourceLessGanglieChecks.LightningKeepsJudgmentButSkipsMissingSourceAndColdRestores),
    ("Ganglie source guard: sourced punishment and condition shape", SourceLessGanglieChecks.SourcedJudgmentStillPunishesOriginalParticipantAndConditionShapeIsValidated),
    ("Fixed-seed all-AI identity match and command replay", TacticalAiChecks.FixedSeedIdentityReplay),
    ("AI policy versions validate and replay deterministically", TacticalAiChecks.PolicyReplay),
    ("AI published materials: foreign Xiansi native payment cold", AiPublishedMaterialChecks.ForeignXiansiMaterialsUsePublishedOwnerPileAndPayNativeSlashCold),
    ("AI published materials: round once cardless Slash native quota cold", AiPublishedMaterialChecks.RoundOnceCardlessSlashScoresWithoutPhysicalMaterialAndReturnsCold),
    ("Mobile Kanpo: AI pays published black equipment counterspell cold", MobileKanpoEquipmentAiChecks.AiPaysPublishedBlackEquipmentCounterspellOnCurrentPolicyCold),
    ("targeted tricks finish when the target spends its last card on Nullification", TargetLossChecks.LastNullification),
    ("hand guidance is private, read-only and agrees with legal actions", HandGuidanceChecks.ReadOnlyAndPrivate),
    ("accepted command journals serialize and replay deterministically", CommandJournalReplay),
    ("command checkpoints restore a paused private prompt deterministically", CheckpointRestore),
    ("command checkpoints reject same-version content drift", CheckpointRejectsSameVersionContentDrift),
    ("initial deal registers every physical card in one zone", InitialDealCardZones),
    ("invalid single and batch moves are atomic", InvalidCardMovesAreAtomic),
    ("Slash and Dodge pass through the Processing zone", SlashAndDodgeProcessing),
    ("card inventory is conserved at every public boundary", CardInventoryConservation),
    ("observers run only after the public operation commits", ObserversRunPostCommit),
    ("typed host events are committed, ordered and deterministic", TypedEventStream),
    ("slash resolution exposes a serializable frame stack", ResolutionFrameStack),
    ("duel alternates Slash responses through a typed window", DuelResponseFlow),
    ("Nullification resolves a private multi-layer trick window", NullificationFlow),
    ("PeachGarden resolves a paused multi-target recovery", PeachGardenFlow),
    ("FiveGrains reveals public cards with private draft prompts", FiveGrainsFlow),
    ("target-card prompts expose opaque slots and replay without hidden identities", TargetCardChecks.OpaqueSlotFlow),
    ("native field tricks mask equipment bone targets and face-down gain cold", NativeFieldTrickBoneChecks.NativeFieldTricksMaskBoneTargetNamesCold),
    ("Mobile Duodao: occupied weapon slot offers only the masked bone cold", BoundaryPanZhangMaZhongMobileBoneChecks.DuodaoUsesActualWeaponSlotAndMasksBoneCold),
    ("target-card preselection survives native nullification and replay without second picker", TargetCardChecks.PreselectedSlotSurvivesNullificationAndReplay),
    ("FireAttack reveals privately then resolves typed fire damage", FireAttackFlow),
    ("dying response can pause and recover with a private Peach", DyingResponseFlow),
    ("throwing observers are isolated after commit", ObserverFailuresAreIsolated),
    ("synchronous observers cannot advance the engine reentrantly", ReentrantAdvanceIsRejected),
    ("an unknown phase fails fast", UnknownPhaseFailsFast),
    ("snapshot is JSON serializable", SnapshotSerialization),
    ("Boundary Zhang Fei cancellation next real Use freeze", BoundaryZhangFeiChecks.CancellationAndUseFreeze),
    ("Mobile boundary Cao Cao: native claim children precede draw and cardless damage cold", BoundaryCaoCaoMobileChecks.NativeClaimChildrenPrecedeDrawAndCardlessDamageStillDrawsCold),
    ("Mobile boundary Cao Cao: death during the claim stops the following draw", BoundaryCaoCaoMobileChecks.OwnerDeathDuringClaimStopsTheFollowingDraw),
    ("Classic Guzheng actual discard scope, optional claim and command replay", ClassicGuzhengChecks.ActualDiscardScopeAndOptionalClaimReplay),
    ("OL Wu Jing Liubing: original colorless Slash materials and command replay", WuJingChecks.LiubingClaimsOriginalColorlessSlashMaterialsCold),
    ("OL Jingzhong: one claim per multi-material use, separate gain windows and replay", OlJingzhongChecks.MultiMaterialClaimKeepsMovementWindowsAndUsesOneOfThreeClaims),
    ("OL Guzheng: immediate same-source batch, paid children and command replay", OlGuzhengChecks.ImmediateSameSourceBatchAndPaidChildrenReplay),
    ("Wushuang Guzheng: equipment return, original discard entry and command replay", WushuangGuzhengChecks.EquipmentReturnAndOriginalEntryClaimReplay),
    ("Classic Luoying: genuine foreign club discard and judgment, no recast", ClassicLuoyingChecks.OnlyOtherPlayersGenuineClubDiscardAndJudgmentCanBeClaimed),
    ("Luoying (Classic, OL, Mobile): old discard window cannot claim a newer pile entry", ClassicLuoyingChecks.OldDiscardWindowCannotClaimNewPileEntry),
    ("OL Boundary Jiang: first genuine discard batch, shared kinds and exact batch claim", OlBoundaryJiangChecks.FirstGenuineBatchOffersOnceAndClaimsItsQualifyingEntries),
    ("Mobile Youyi: collects genuine foreign discard in the actual phase", MobileYouyiChecks.CollectsActualPhaseDiscardWithoutInvocationPhase),
    ("OL Cao Teng Jianxiong: draw child and original group material claim", OlCaoTengJianxiongChecks.DrawChildPrecedesOriginalGroupMaterialClaim),
    ("OL Xingbu: frozen reveal and owned cleanup command replay", XingbuRevealChecks.FrozenPublicRevealAndOwnedCleanupReplay),
    ("Mou Deng Ai Jigu: original used discard cannot claim a same-card rediscard", JiguDiscardEntryChecks.JiguDoesNotCollectSameDodgeMaterialAfterRediscard),
    ("Le Mi Heng Jigu: Armor bone leaves four native draws cold", LeMiHengJiguBoneChecks.JiguCountsArmorBoneAndDrawsFourCold),
    ("Le Mi Heng Sirui: concealed equipment bone uses the masked conversion name cold", LeMiHengSiruiBoneChecks.SiruiConvertsConcealedEquipmentBoneCold),
    ("Le Mi Heng Sirui: borrowed Sword uses masked bone during actual Play cold", LeMiHengSiruiBorrowedBoneChecks.KeepsOriginalMaskedBoneThroughBorrowedSlashCold),
    ("OL Boundary Jiang: typed Zhifou discard opens the original batch", NativeCollectedDiscardProjectionChecks.CaoXianTypedDiscardOpensJiangOnItsOriginalBatch),
    ("Dongxin: reclaim only the original paid discard entry", OlDongxinChecks.ReclaimRetainsOriginalPaidEntry),
    ("OL Douyu: private swap preserves original top payment cold", OlDouyuChecks.PrivateSwapPreservesOriginalTopPaymentCold),
    ("mobile Lieren: skip the Zongshi card rediscarded before Pindian finish", MobileLierenChecks.TiedPindianSkipsCardClaimedAndRediscardedBeforeFinish),
    ("Ordinary Xun Chen: Fenglve skips its source already claimed by Zongshi", OrdinaryXunChenChecks.FenglveGiftContinuesWhenZongshiAlreadyClaimedItsSource),
    ("Shenduan: original winning entry bottoms before King draw and replays", WuLuKangShenduanChecks.WinningOriginalEntryBottomsBeforeKingDrawAndReplays),
    ("Shenduan: empty hand Tianyi pays original equipment for maximum cold", WuLuKangShenduanChecks.EmptyHandTianyiPaysActualEquipmentForMaximumCold),
    ("mobile Jian Yong Zongshi uses the original simultaneous Pindian entry", BoundaryJianYongMobileChecks.FirstComparisonObtainsCommonCardAndSecondUsesOriginalEntries),
    ("Mobile Sun Ce: Zhiba original pair claim and decline cold", BoundarySunCeMobileChecks.ZhibaClaimsOriginalPairAfterColdRestore),
    ("OL Boundary Zhiba: source claims original tie entries or declines cold", BoundarySunCeZhibaChecks.SourceClaimsOriginalTieEntriesOrDeclinesAfterColdRestore),
    ("OL Boundary Zhiba: earlier claim leaves one entry and opponent win closes entitlement", BoundarySunCeZhibaChecks.EarlierClaimLeavesOnlyOriginalSurvivorAndOpponentWinDoesNotOffer),
    ("OL Wang Lang Gushe cleans original simultaneous Pindian materials in order", OlGusheChecks.ThreeComparisonsCleanOriginalMaterialsInOrderAndReplay),
    ("OL Hanzhan: Tianyi claims only maximum effective Slash entries cold", BoundaryTaiShiCiChecks.TianyiClaimsOnlyMaximumEffectiveSlashEntriesCold),
    ("OL Hanzhan: Gushe claims the shared maximum only once", BoundaryTaiShiCiChecks.GusheClaimsSharedMaximumOnlyOnce),
    ("OL Boundary Zhiba: Hanzhan without any Slash keeps the source claim", BoundarySunCeZhibaChecks.HanzhanWithoutSlashKeepsTheSourceClaim),
    ("OL Boundary Zhiba: Hanzhan claims the original tied Slashes after source declines", BoundarySunCeZhibaChecks.HanzhanTakesOriginalTiedSlashesAfterSourceDeclines),
    ("Mobile Sun Ce: Zhiba first claim before challenger's Hanzhan cold", BoundarySunCeMobileChecks.ZhibaHasFirstClaimBeforeChallengersHanzhan),
    ("OL Boundary Zongxuan: first actual Zhifou discard freezes the upper-seat batch", OlBoundaryZongxuanChecks.ZhifouFirstPreviousDiscardOffersOriginalBatchOnce),
    ("classic Luoying claims only the effective Club from native Zhifou", LuoyingNativeDiscardChecks.ZhifouOffersOnlyTheActualClubDiscard),
    ("Anniversary Diyin: seventh loss claims only the next original discard entry", AnniversaryDiyinChecks.SeventhLossClaimsOnlyTheNextOriginalDiscardEntry),
    ("Mou Xiahou Dun Qingjian cannot collect an old discard entry after rediscard", MouQingjianDiscardEntryChecks.QingjianCannotCollectTheNewEntryThroughAnOldDiscardWindow),
    ("OL Yisuan: paid maximum HP leaves the re-discarded Trick at its newer entry cold", OlYisuanChecks.PaidMaximumHpCannotObtainTheSameTrickAtANewerDiscardEntryCold),
    ("OL Yisuan: used Iron Chain pays for its exact native discard once cold", OlYisuanChecks.UsedIronChainPaysForItsExactNativeDiscardOnceCold),
    ("OL Fu Rong Xiaosi offers only the original discard payments", FuRongDiscardEntryChecks.XiaosiOffersOnlyTheOriginalPaymentEntries),
    ("OL Boundary Zongxuan: first previous discard cannot place same card at a newer entry cold", OlBoundaryZongxuanChecks.FirstPreviousDiscardCannotPlaceTheSameCardAtANewerEntryCold),
    ("Mobile Zhongchun: Bique material receipts qualify the actual Ending actor", MobileZhongchunChecks.BiqueDiscardMaterialsQualifyAtEndingAndReplay),
    ("Anniversary Chiying: original discard does not transfer a basic at a newer entry cold", AnniversaryGaoXiangChecks.ChiyingCannotTransferABasicAtANewerDiscardEntryCold),
    ("OL Silv: refunds the native Bique discard to its actual holder", OlSilvChecks.BiqueDiscardRefundsTheMarkedEntityToItsActualHolder),
    ("Qu Huang runtime: Nishou keeps the original equipment entry through re-discard cold", QuHuangRuntimeChecks.NishouCannotUseEquipmentFromANewerDiscardEntryCold),
    ("Mobile Shi Huang Zu Duanyang cannot store a newer entry through an old discard window cold", ShiHuangZuDiscardEntryChecks.DuanyangCannotStoreTheNewEntryThroughAnOldDiscardWindowCold),
    ("Spring Autumn Shi Huang Zu: choose an original Duanyang Slash and use it at its Discard end cold", SpringAutumnShiHuangZuDuanyangChecks.ChoosesOneOriginalSlashAndUsesItAtItsDiscardPhaseEndCold),
    ("Spring Autumn Shi Huang Zu: mobile control randomizes the same original Duanyang batch", SpringAutumnShiHuangZuDuanyangChecks.MobileControlStillRandomizesTheSameOriginalBatch),
    ("Spring Autumn Shi Pang Xi: current hand and mobile received cards trigger different riders cold", SpringAutumnShiPangXiKuangxiangChecks.WholeHandAndReceivedCardsTriggerDifferentEditionsCold),
    ("Spring Autumn Shi Pang Xi: an exchange to zero arms only a later genuine loss", SpringAutumnShiPangXiKuangxiangChecks.SwapToEmptyHandOnlyArmsLaterLosses),
    ("Spring Autumn Shi Pang Xi: partner hand loss lasts until the next actual owner Play cold", SpringAutumnShiPangXiKuangxiangChecks.PartnerLossWorksUntilTheNextActualOwnerPlayCold),
    ("OL Mo Diao Chan Qingshi: original non-use discard entry survives or is relinquished", OlMoDiaoChanQingshiChecks.RecaptureUsesTheOriginalNonUseDiscardEntry),
    ("OL Mo Diao Chan Huanhuo: paid promise waits for recipient actual Play cold", OlMoDiaoChanHuanhuoTurnChecks.PaidPromiseWaitsForRecipientActualPlayCold),
    ("Mou Lu Bu Liyu: paid Wushuang survives foreign turn and expires on recipient return cold", MouLuBuLiyuTurnReturnChecks.PaidWushuangSurvivesForeignTurnAndExpiresOnRecipientReturnCold),
    ("Anniversary Chiying: same physical card pays once for each different victim cold", AnniversaryGaoXiangChecks.ChiyingAcceptsTwoPaymentsOfTheSameCardFromDifferentVictimsCold),
    ("OL Boundary Liu Feng Qinling preserves the original discard cost entry cold", BoundaryLiuFengDiscardEntryChecks.QinlingCannotStoreTheLaterEntryOfItsDiscardedCostCold),
    ("Shi Wei Yan Yinzhan: Chengshi returns only the original discard entry", ShiWeiYanChecks.YinzhanChengshiReturnsOnlyTheOriginalDiscardEntry),
    ("OL Xunxian preserves its original settled-use discard entry cold", OlXunxianChecks.XunxianCannotGiveANewerEntryOfItsSettledUseCold),
    ("OL Xunxian: printed counterspell gives its exact own or Haoshi material cold", OlXunxianNativeCounterspellChecks.PrintedCounterspellGivesItsExactOwnOrHaoshiMaterialCold),
    ("OL Kong Shu Fuchao: frozen draw queue and live discard count after native child cold", OlKongShuFuchaoRoundDrawChecks.FrozenDrawQueueAndLiveDiscardCountAfterNativeChildCold),
    ("OL Kong Shu Leiluan: last hand draw allows Zenrun before current-turn Trick and disable cold", OlKongShuLeiluanDrawReplacementChecks.LastHandDrawAllowsZenrunBeforeCurrentTurnTrickAndDisableCold),
    ("Mou Zhuge Liang Wujing: self-used Dodge against actionless native Slash grants no allowance cold", MouZhugeLiangWujingDiscardChecks.DodgeUsedAgainstNativeSlashWithoutActionDoesNotGrantAllowanceCold),
    ("OL Li Wan Lianju: next Ending returns recipient-used foreign Nullification cold", OlLiWanLianjuForeignResponseChecks.IssuedOppositeColorReturnUsesRecipientsOwnOrBorrowedNullificationCold),
    ("Shi Xiahou Ba Poxi: only the original discard entry pays for the Slash cold", ShiXiahouBaDiscardEntryChecks.PoxiCannotUseTheSameSlashFromALaterNativeCleanupCold),
    ("Mou Dong Cheng Baojia: claims only the original Lightning finish entry", MouDongChengBaojiaDiscardEntryChecks.BaojiaClaimsOnlyTheOriginalLightningFinishEntry),
    ("Mou Dong Cheng Baojia: claims the original death discard after chained Lightning", MouDongChengBaojiaDiscardEntryChecks.BaojiaClaimsTheOriginalDeathDiscardAfterChainedLightning),
    ("Mou Dong Cheng Baojia: paid protection delivers original armor to Gujing cold", MouDongChengBaojiaRedirectedGainChecks.PaidProtectionDeliversOriginalArmorToGujingCold),
    ("OL Tongxie: completed Slash follows up after Xunxian gives its card cold", OlTongxieChecks.TongxieFollowsCompletedSlashAfterXunxianGivesItsMaterialCold),
    ("Shi Zhang Yan Xiaoge preserves its original Feijing discard entry cold", ShiZhangYanDiscardEntryChecks.XiaogeCannotObtainANewerEntryOfTheFeijingPaymentCold),
    ("Spring Autumn Shi Zhang Yan: each Feijing discard and child precede the next private pick cold", SpringAutumnShiZhangYanFeijingChecks.FirstDiscardAndChildPrecedeSecondPrivateSelectionCold),
    ("Spring Autumn Shi Zhang Yan: mobile control reveals both committed hands before discarding", SpringAutumnShiZhangYanFeijingChecks.MobileControlRevealsBothCommitmentsBeforeAnyDiscard),
    ("Elite Shi Zhang Yan: repeated Slashes respect the separate Feijing path limits cold", SpringAutumnShiZhangYanFeijingChecks.ElitePathsRespectTheirTurnLimitsCold),
    ("Mou Xun Yu Bizuo: excludes an earlier use entry after rediscard", MouXunYuBizuoDiscardEntryChecks.BizuoExcludesAnEarlierUseThatReenteredByDiscard),
    ("Mobile Boundary Shuangxiong preserves the original Duel response discard entry cold", BoundaryMobileShuangxiongDiscardEntryChecks.ShuangxiongCannotClaimANewerEntryOfAnOpponentDuelResponseCold),
    ("Mobile Boundary Shuangxiong collects both native Zhangba response entries without completion observer cold", BoundaryMobileShuangxiongDiscardEntryChecks.ShuangxiongCollectsBothNativeZhangbaDiscardEntriesWithoutCompletionObserverCold),
    ("OL SP Liu Bei Jinglei: give only the original adjustment entry cold", OlSpLiuBei664Checks.JingleiCannotGiveTheSameCardAtANewerDiscardEntryCold),
    ("Mou Ju Shou Muwang: later entry after missed return", MouJuShouMuwangDiscardEntryChecks.MuwangRecoversOnLaterDiscardAfterAnEarlierClaimSettles),
    ("OL Boundary Cheng Pu Chunlao preserves the original adjacent discard entry cold", OlBoundaryChengPuChunlaoDiscardEntryChecks.ChunlaoCannotStoreANewerSlashCleanupThroughAnOldAdjacentDiscardCold),
    ("Shanhe Source Dingxi: original use discard entry", ShanheSourceDingxiDiscardEntryChecks.DingxiClaimsOnlyItsOriginalUseDiscardEntry),
    ("OL Boundary Beige: matching rank refunds only the original payment entry cold", OlBoundaryBeigeChecks.BeigeRefundsOnlyTheOriginalMatchingRankPaymentCold),
    ("Shanhe Source Naman: claims only original native response costs cold", ShanheSourceNamanDiscardEntryChecks.NamanCannotClaimARedroppedNativeResponseCostCold),
    ("Boundary Tianxiang: gift original paid discard entry", BoundaryXiaoQiaoTianxiangDiscardEntryChecks.TianxiangGiftsOnlyTheOriginalPaidDiscard),
    ("OL Qinghe Zengou invalidates Dodge without reclaiming a newer entry cold", OlQingheZengouDiscardEntryChecks.ZengouInvalidatesThePaidDodgeWithoutTakingANewerDiscardCold),
    ("Classic Zongxuan: own discard requires its original pile entry cold", OwnDiscardZongxuanChecks.ClassicZongxuanOnlyPlacesItsOriginalDiscardEntryCold),
    ("Mobile Boundary Zongxuan: own discard requires its original pile entry cold", OwnDiscardZongxuanChecks.MobileBoundaryZongxuanOnlyPlacesItsOriginalDiscardEntryCold),
    ("Friend Xiaxing: original Xuanjian discard entry", FriendXiaxingDiscardEntryChecks.XiaxingCannotSpendMarksOnAnOldDiscardEntry),
    ("Shanhe Source Chunlao 3161: original distance-one discard entry cold", ShanheSourceChunlao3161DiscardEntryChecks.SourceChunlao3161OffersOnlyTheDiscardersOriginalDistanceOneEntryCold),
    ("Classic Shenduan: only the original black basic discard can become Supply Shortage cold", ClassicShenduanDiscardEntryChecks.ShenduanOnlyUsesItsOriginalBlackBasicDiscardCold),
    ("Classic Zhongyong: original response Dodge discard entry cold", ClassicZhouCangZhongyongDiscardEntryChecks.ZhongyongCannotGiftANewerEntryOfTheOriginalDodgeCold),
    ("Classic Zhongyong: red Dodge gain child blocks the recipient Slash cold", ClassicZhouCangZhongyongGiftReturnChecks.RedDodgeGainChildBlocksRecipientSlashCold),
    ("Anniversary Jie Zhou Cang: mixed Zhongyong gift draws before the native Slash cold", AnniversaryJieZhouCangZhongyongChecks.MixedGiftDrawsBeforeTheRecipientUsesSlashCold),
    ("Anniversary Jie Zhou Cang: red Zhongyong gift opens an anchored native Fangtian Slash cold", AnniversaryJieZhouCangZhongyongChecks.RedGiftUsesAnAnchoredNativeFangtianSlashCold),
    ("Anniversary Jie Zhu Zhi: complementary Anguo minimums allow private mixed recast cold", AnniversaryJieZhuZhiAnguoChecks.ComplementaryMinimumsAllowPrivateMixedRecastCold),
    ("Anniversary Jie Zhu Zhi: missing Anguo minimum or optional zero causes no recast", AnniversaryJieZhuZhiAnguoChecks.MissingMinimumSuppressesRecastAndZeroFinishesCleanly),
    ("Anniversary Jie Zhu Zhi: full-health Anguo target leaves recovery for the injured owner", AnniversaryJieZhuZhiAnguoChecks.FullHealthTargetLeavesRecoveryForInjuredOwner),
    ("Classic Funan: original counterspell discard entry", ClassicFunanDiscardEntryChecks.FunanCannotClaimARediscardedCounterspellFromItsOldResponse),
    ("Classic Lijun: the old Slash cannot gift a rediscarded material cold", ClassicLijunDiscardEntryChecks.LijunCannotGiftTheRediscardedMaterialOfTheOldSlashCold),
    ("Classic Xingshang: original death cleanup entries cold", ClassicCaoPiXingshangDiscardEntryChecks.XingshangClaimsUntouchedDeathEquipmentButCannotClaimTheRedroppedHandCardCold),
    ("Mobile Funan: original accepted counterspell entry", MobileFunanDiscardEntryChecks.FunanCannotClaimARediscardedCounterspellAfterAnEarlierAcceptedCandidate),
    ("Classic Zhongyong: the original Slash cannot be gifted after delivery and rediscard cold", ClassicZhongyongOriginalSlashChecks.ZhongyongCannotGiftTheRediscardedOriginalSlashCold),
    ("Classic Upgraded Funan: original accepted counterspell entry", ClassicUpgradedFunanDiscardEntryChecks.UpgradedFunanCannotClaimARediscardedCounterspell),
    ("Mobile Shi Huang Chong Cujun: both actual discards settle after the first gain child cold", ShiHuangChongCujunClaimChecks.CujunCompletesBothDiscardClaimsAfterFirstGainChildCold),
    ("Mobile Shi Huang Chong Cujun: claims original physical Cold Slash and ordinary Slash cold", ShiHuangChongCujunClaimChecks.CujunClaimsPhysicalColdSlashFromOriginalDiscardPhaseCold),
    ("OL Liu Qi Wenji: same-name response restriction requires actual gift delivery cold", OlLiuQiWenjiDeliveryChecks.WenjiArmsSameNameOnlyAfterActualDeliveryCold),
    ("OL Liu Qi Wenji: paid restriction follows Liu Qi as actual Duel user cold", OlLiuQiWenjiActorReplacementChecks.PaidSameNameRestrictionFollowsLiuQiAsUserCold),
    ("OL Tian Yu Zhuitao: issued distance expires on actual damage while suppressed cold", OlTianYuZhuitaoIssuedDistanceChecks.IssuedZhuitaoExpiresOnActualDamageWhileSourceIsSuppressedCold),
    ("Classic Kuizhu: actual Bijing discards count in its own phase cold", ClassicSunLiangKuizhuDiscardBudgetChecks.KuizhuCountsActualBijingDiscardsInItsOwnPhaseCold),
    ("Anniversary Cangming: Xingshang preserves edition scope for original Ming death discard", AnniversaryCangmingDeathCleanupChecks.XingshangKeepsEditionScopeForOriginalMingDeathDiscardCold),
    ("OL Xu Rong Shajue: original dying Slash cannot be claimed after prior native delivery cold", OlXuRongShajueMaterialChecks.ShajueReplenishesButCannotClaimAnAlreadyDeliveredSlashCold),
    ("Classic Guizao: actual phase discards use distinct effective suits cold", ClassicSunZiLiuFangGuizaoDiscardSuitsChecks.GuizaoUsesActualDiscardSuitsAndRejectsEffectiveDuplicatesCold),
    ("Mou Xu Sheng Yizhen: original same-color discard entries cold", MouXuShengYizhenDiscardEntryChecks.YizhenRecoversOnlyItsOriginalSameColorPaymentsCold),
    ("Boundary Baonue: earlier claim keeps recovery and original judgment return cold", BoundaryDongZhuoBaonueJudgmentClaimChecks.BaonueRecoversAfterAnEarlierClaimOfTheSameJudgmentCardCold),
    ("Mobile Shi Huang Chong Sili: only the first actual health change offers after refusal cold", ShiHuangChongSiliFirstHealthChecks.SiliOnlyOffersTheFirstActualHealthChangeEvenAfterRefusalCold),
    ("Mobile Shi Huang Chong Sili: gains printed elemental Slashes with discard priority cold", ShiHuangChongSiliFirstHealthChecks.SiliGainsPrintedElementalSlashWithDiscardPriorityCold),
    ("Classic Luoshen: Tiandu keeps the original claim and Luoshen continues cold", ClassicZhenJiLuoshenJudgmentEntryChecks.LuoshenContinuesAfterTianduAndUsesTheNextJudgmentEntryCold),
    ("Classic Tieqi: claimed red judgment still prohibits Dodge and stays in hand cold", ClassicTieqiTianduJudgmentEntryChecks.ClaimedRedJudgmentStillProhibitsDodgeAndStaysInHandCold),
    ("Classic Kangkai: Jilei forbids use of the gifted equipment cold", ClassicCaoAngKangkaiEquipmentChecks.KangkaiCannotUseEquipmentForbiddenByJileiCold),
    ("Classic Juxiang: claims only the original native Barbarian cleanup cold", ClassicJuxiangOriginalBarbarianChecks.JuxiangCannotClaimTheRediscardedOriginalBarbarianCold),
    ("Classic Huoshou: later native Barbarian damage is sourceless after Meng Huo dies cold", ClassicHuoshouDamageSourceChecks.HuoshouDeathLeavesLaterBarbarianDamageWithoutSourceCold),
    ("Mobile Yiji: first recipient death returns or finishes the match cold", MobileGuoJiaYijiGainReturnChecks.FirstYijiRecipientDeathReturnsToLiveChoicesOrFinishesTheMatchCold),
    ("Anniversary Pingxi: first discard child returns or finishes the match cold", AnniversaryWangChangPingxiTerminalChecks.FirstPingxiDiscardDeathReturnsToTheOriginalGroupOrFinishesCold),
    ("Classic Shicai: tops only the original completed Slash cold", ClassicShicaiOriginalSlashChecks.ShicaiCannotTopTheRediscardedOriginalSlashCold),
    ("OL Chenqing: actual Peach user supplies the allied Jiuyuan bonus cold", OlChenqingRescueAttributionChecks.ChenqingPeachUsesActualPayerFactionForJiuyuanCold),
    ("Shi Guo Yuan Qingdao: empty hand omits use and keeps real benefits cold", ShiGuoYuanChecks.QingdaoOmitsEmptyHandUseAndKeepsRealBenefits),
    ("Shi Guo Yuan Peak Qingdao: discard-only acquisition and native draw fallback cold", ShiGuoYuanChecks.PeakQingdaoClaimsDiscardOrDrawsCold),
    ("OL Souying: Wooden Ox equipment but not stored grain is discardable cold", OlHuaManSouyingWoodenOxChecks.SouyingCanDiscardTreasureButCannotDirectlyDiscardItsGrainCold),
    ("OL Buqu: own Play recovery allows Liangzhu cold", OlBoundaryBuquRecoveryChecks.BuquInOwnPlayQualifiesRealLiangzhuAndDrawCold),
    ("Happy Feifu: stores only its original paid Dodge entry cold", HappyZhenJiFeifuDiscardEntryChecks.FeifuStoresOnlyTheOriginalPaidDodgeEntry),
    ("Mobile Shi Sun Shao Zhuji: actual recovery applies Shanhe Yaoli cold", MobileShiSunShaoRecoveryChecks.ZhujiRecoveryAllowsOneActualShanheYaoliBonusCold),
    ("Elite I Shi Sun Shao Zhuji: historical draw and recovery choices cold", EliteShiSunShaoChecks.FirstTestZhujiOffersDrawAndRecoverCold),
    ("OL Xili: Wooden Ox equipment but not stored grain is discardable cold", OlHuaManXiliWoodenOxChecks.XiliCanDiscardTreasureButCannotDirectlyDiscardItsGrainCold),
    ("OL Jingzhong: actual hand discard color cold", OlJingzhongChecks.JingzhongCountsTheEffectiveColorOfActualHandDiscardsCold),
    ("Mobile Youyi: paid group recovery reaches unequal Qiao pools cold", MobileYouyiGroupRecoveryChecks.YouyiKeepsItsPaidGroupRecoveryAcrossUnequalQiaoPoolsCold),
    ("OL Shoufu: basic talisman bars its holder native dying Peach cold", OlZhangLingShoufuDyingPeachChecks.BasicShoufuBlocksOnlyItsHoldersNativeDyingPeachCold),
    ("Classic Cao Zhi Jiushi: Shoufu Basic talisman blocks both dying Wine uses cold", ClassicCaoZhiJiushiShoufuChecks.BasicTalismanBlocksPhysicalAndJiushiDyingWineCold),
    ("Happy Qiao: ordinary distance needs no scalar HP cold", CardGame.Core.Tests.HappyShenDaXiaoQiaoChecks.OrdinaryDistanceIgnoresUnusedHealthComparisonsCold),
    ("Mobile Mingzhe: original Dismantlement hand suit cold", MobileZhugeJinMingzheDiscardSuitChecks.DismantlementUsesTheOriginalHandSuitForMingzheCold),
    ("OL Tanbei: issued target ban bars its actor native dying Peach cold", OlGuoSiTanbeiDyingPeachChecks.TanbeiTargetProhibitionBlocksOnlyGuoSiDyingPeachCold),
    ("OL Yaner: each actual draw pair owns its independent benefit cold", OlPanShuYanerChecks.YanerGrantsEachRealDrawPairItsOwnBenefitCold),
    ("OL Yaner: two native Slash materials empty one hand and offer once cold", OlPanShuYanerChecks.YanerOffersOneChoiceForTwoMaterialLastHandLossCold),
    ("Happy Renjie: actual self discard executor cold", HappySimaYiRenjieDiscardExecutorChecks.RenjieCountsOnlyTheActualSelfDiscardExecutorCold),
    ("Wumiao Zhizhe: paid equipment returns when its slot is abolished cold", WumiaoZhizheEquipmentReturnChecks.ZhizheReturnsPaidEquipmentWhenSlotIsAbolishedBeforePlacementCold),
    ("OL Luochong: paid option and target stay reserved during nested Dying cold", OlTengFangLanLuochongChecks.LuochongReservesItsPaidOptionAndTargetDuringNestedDyingCold),
    ("Anniversary Saowei: cannot obtain a later discard of delivered Slash cold", AnniversaryQiaoRuiSaoweiDiscardEntryChecks.SaoweiCannotObtainANewerDiscardOfAnAlreadyDeliveredSlashCold),
    ("Classic Funan: gifts the directly answered counterspell entry cold", ClassicFunanRespondedCounterspellChecks.FunanGiftsOnlyTheDirectlyAnsweredCounterspellEntryCold),
    ("Mobile Shi Lv Yi Shishi: only the owners direct counterspell blocks the damager cold", MobileShiLvYiShishiCounterspellChecks.ShishiBlocksOnlyCounterspellAgainstTheOwnersDirectNodeCold),
    ("Mobile Fenyin: own native counterspell keeps its frozen color and previous use cold", MobileFenyinCounterspellColorChecks.OwnCounterspellKeepsFrozenColorAndPredecessorCold),
    ("Classic Funan: Gujing redirected original gain has no responder restriction cold", ClassicFunanRedirectedGainChecks.GujingRedirectDoesNotRestrictDodgeSeatCold),
    ("Mou Yu Jin Jieyue: redirected equipment gift returns the original Ending cold", MouYuJinJieyueRedirectedGiftChecks.RedirectedEquipmentGiftReturnsTheOriginalEndingCold),
    ("Mobile Boundary Zhang Ni Wurong: simultaneous hand and equipment gift uses one batch cold", MobileBoundaryZhangNiWurongGiftBatchChecks.WurongPaysOneMixedHandEquipmentGiftBatchCold),
    ("Anniversary Jie Zhang Ni: Wurong simultaneous reveals retain the shown owner's card cold", AnniversaryJieZhangNiChecks.WurongShowsTheTwoSelectedEntitiesAndKeepsTheOwnersCardCold),
    ("Anniversary Jie Zhang Ni: Shizhi recovers on damage from the converted Slash cold", AnniversaryJieZhangNiChecks.ShizhiRecoversFromTheActualConvertedHitCold),
    ("Anniversary Jie Zhang Ni: Shizhi affects the judged Dodge identity only at one HP cold", AnniversaryJieZhangNiChecks.ShizhiChangesTheJudgmentIdentityAtOneHpCold),
    ("OL Sima Zhou Caiwang: Najiang obtain retains original Gujing equipment cold", OlSimaZhouCaiwangRetainedGainChecks.NajiangCaiwangRetainsOriginalGujingEquipmentCold),
    ("Mobile Boundary Sidi: first native Shensu Slash consumes private forecast cold", MobileBoundarySidiShensuChecks.SidiConsumesFirstActualShensuSlashCold),
    ("Mobile Shi Zhang Ren Fuan: only original Slash damage opens follow-up cold", MobileShiZhangRenFuanDamageChecks.FuanRequiresDamageFromItsOriginalSlashCold),
    ("Mobile Shi Chen Jiao Ceduan: only original Slash damage earns the draw cold", MobileShiChenJiaoCeduanDamageChecks.CeduanRewardsOnlyDamageFromItsOriginalSlashCold),
    ("OL Deng Zhong Gengzhan: original Slash allowance ends before Hongji Play cold", OlDengZhongGengzhanActualPlayChecks.GengzhanQuotaEndsWithTheFirstActualPlayCold),
    ("Mobile Zhang Song Qiangzhi: inserted Play cannot reuse earlier revealed category cold", MobileZhangSongQiangzhiPhaseChecks.DeclinedInsertedPlayRevealDoesNotReuseEarlierCategoryCold),
    ("Anniversary Jie Zhang Song: two-card Xiantu requires any damage in its original Play cold", AnniversaryJieZhangSongChecks.XiantuGiftsTwoAndRequiresAnyActualDamageCold),
    ("Anniversary Jie Chen Qun Pindi: actual turn categories and phase targets cold", AnniversaryJieChenQunChecks.PindiSeparatesTurnCategoriesFromPhaseTargetsCold),
    ("Anniversary Jie Bu Lian Shi Anxu: private transfer and independent benefits cold", AnniversaryJieBuLianShiChecks.AnxuTransfersPrivateSlotAndAppliesIndependentBenefitsCold),
    ("Anniversary Jie Bu Lian Shi Zhuiyi: living count and killer exclusion cold", AnniversaryJieBuLianShiChecks.ZhuiyiExcludesKillerAndUsesLivingCountCold),
    ("Anniversary Jie Guan Ping Longyin: matching paid rank restores spent Jiezhong cold", AnniversaryJieGuanPingChecks.LongyinRestoresOnlySpentJiezhongFromMatchingNativePaymentCold),
    ("Mobile Shi Zhang Ren Fuan: relaunch records another suit and cannot chain cold", MobileShiZhangRenFuanDamageChecks.FuanRelaunchRecordsAnotherSuitAndCannotChainCold),
    ("Classic Juxiang: skips the actual Barbarian user and reaches the next claimant cold", ClassicJuxiangOriginalBarbarianChecks.JuxiangSkipsTheActualUserAndReachesTheEligibleClaimantCold),
    ("Classic Jili: original attack range before equipment installation cold", ClassicShaMoKeJiliEquipmentTimingChecks.JiliUsesTheOriginalAttackRangeBeforeInstallingEquipmentCold),
    ("Mobile Boundary Qiaomeng: claims the original discard of the damaged target mount cold", BoundaryMobileQiaomengDiscardEntryChecks.QiaomengClaimsOnlyTheOriginalDiscardOfTheDamagedTargetsMountCold),
    ("Happy Wei Yan Ezhi: uses only the original discarded bone cold", HappyWeiYanEzhiDiscardEntryChecks.EzhiUsesOnlyTheOriginalDiscardedBoneCold),
    ("Happy Wei Yan Gujing: physical bone occupies its chosen slot without printed effects cold", HappyWeiYanEzhiDiscardEntryChecks.GujingBoneOccupiesChosenSlotWithoutPrintedEffectsCold),
    ("Happy Wei Yan Gujing: Silver Lion bone departure does not recover cold", HappyWeiYanEzhiDiscardEntryChecks.GujingSilverLionBoneDoesNotHealOnDepartureCold),
    ("OL Zhang Hua Bihun: Gujing redirected equipment keeps the actual cancellation child cold", OlZhangHuaBihunRedirectedGainChecks.GujingRedirectedEquipmentKeepsTheActualCancellationChildCold),
    ("Native equipment invocation: physical and virtual Bagua identity cold", NativeEquipmentInvocationChecks.BaguaKeepsPhysicalAndVirtualEquipmentIdentityCold),
    ("Shi Chen Zhi: first typed Cao Xian discard alone offers Renxing cold", NativeCollectedDiscardProjectionChecks.CaoXianTypedDiscardConsumesOnlyRenxingOpportunity),
    ("Mobile Boundary Jingce: counts only the paid equipment use that finishes into discard cold", BoundaryMobileJingceEquipmentDiscardChecks.JingceCountsOnlyThePaidEquipmentUseThatFinishesIntoDiscardCold),
    ("Mou Dong Zhuo OL Fengshang: second gift requires its original discard entry cold", MouDongZhuoOlFengshangDiscardEntryChecks.FengshangSecondGiftRequiresItsOriginalDiscardEntryCold),
    ("Mobile Boundary Zongxuan: typed own discard reaches original top placement cold", NativeCollectedDiscardProjectionChecks.CaoXianTypedDiscardOpensOwnMobileZongxuanCold),
    ("Anniversary Cai Yang Xunji: uses original black color of a composite Slash cold", AnniversaryCaiYangXunjiColorChecks.XunjiUsesTheOriginalBlackColorOfACompositeSlashCold),
    ("Anniversary Jie Guan Xing Zhang Bao: Tongxin reach and exact Fuhun hit share both actual parent skills cold", AnniversaryJieGuanXingZhangBaoChecks.TongxinReachesTheOppositeSeatAndFuhunGrantsParentsOnlyOnTheConvertedHitCold),
    ("Anniversary Cai Yang Jiaofeng: first native Slash recovery child returns cold", AnniversaryCaiYangJiaofengRecoveryChecks.FirstNativeSlashRecoveryChildReturnsCold),
    ("Anniversary Cai Yang Jiaofeng: nested paid gain cannot issue first-damage benefits twice cold", AnniversaryCaiYangJiaofengRecoveryChecks.NestedDamageDuringPaidGainDoesNotReissueJiaofengCold),
    ("Anniversary Shen Deng Ai Xianjin: original second damage survives nested third cold", CardGame.Core.Tests.ShenDengAiChecks.XianjinKeepsSecondOccurrenceAfterNestedThirdDamageCold),
    ("Anniversary Shen Deng Ai Xianjin: nested fourth reservation leaves second eligible cold", CardGame.Core.Tests.ShenDengAiChecks.XianjinKeepsSecondOccurrenceAfterNestedFourthReservationCold),
    ("OL Sima Hui Chenghao: continues after first gift is redirected cold", OlSimaHuiChenghaoGainReplacementChecks.ChenghaoContinuesAfterItsFirstGiftIsRedirectedCold),
    ("OL Sima Hui Jianjie: ordered seals grant before only the first actual turn cold", OlSimaHuiJianjieFirstTurnChecks.OrderedSealsGrantBeforeOnlyFirstActualTurnCold),
    ("Shi Dong Zhao Yingjia: issued foreign extra draws before actual start cold", ShiDongZhaoYingjiaPreludeChecks.IssuedForeignExtraDrawPrecedesActualTurnCold),
    ("Shi Dong Zhao Peak Miaolue: only current discard wisdom is offered cold", PeakShiDongZhaoMiaolueChecks.PeakMiaolueUsesOnlyCurrentDiscardWisdomCold),
    ("Anniversary Liu Li Fuli: paid range survives recipient turn and expires at source turn cold", AnniversaryLiuLiFuliTurnChecks.PaidRangeSurvivesRecipientTurnAndExpiresAtSourceTurnCold),
    ("Anniversary Liu Li Dehua: native first-round damage name completes before actual turn cold", AnniversaryLiuLiDehuaRoundChecks.FirstRoundUsesNativeDamageNameBeforeActualTurnCold),
    ("Mobile Wu Xian Fumian: skipped own turn leaves one draw bonus", MobileFumianTurnGapChecks.SkippedOwnTurnLeavesOneDrawBonus),
    ("Shi Zhong Hui: paid Sizi settles only for its issuer cold", ShiZhongHuiSiziIssuanceChecks.OnlyThePayingSiziHolderSettlesItsFirstActualTurnCold),
    ("Shi Zhong Hui Xiezhi: one overflow pays two native Slashes and keeps five cards cold", ShiZhongHuiXiezhiNumericChecks.OneOverflowFundsTwoSlashesAndARealHandLimitCold),
    ("Spring Autumn Shi Zhong Hui Xiezhi: partial overflow funds both limits by the full HP change cold", ShiZhongHuiXiezhiNumericChecks.OverflowFromPartialChargeUsesFullHealthChangeForBothLimitsCold),
    ("Spring Autumn Shi Zhong Hui Yunan: damage awakens and grants the correct Kechang cold", SpringAutumnShiZhongHuiYunanChecks.ActualDamageAwakensAndUsesTheCorrectKechangCold),
    ("Spring Autumn Shi Zhong Hui: paid Sizi survives source loss, drains draws and retires cold", SpringAutumnSiziPaidDurationChecks.PaidSiziSurvivesSourceLossAndRetiresOnDeathCold),
    ("Mobile Boundary Yan Yan Chengshi: takes only the original third Slash discard cold", BoundaryMobileYanYanChengshiDiscardEntryChecks.ChengshiObtainsOnlyTheOriginalThirdSlashDiscardCold),
    ("Mobile Boundary Yan Yan Chengshi: exactly two ordinary Slashes next actual turn cold", MobileBoundaryYanYanChengshiQuotaChecks.ChengshiAllowsExactlyTwoOrdinarySlashesNextActualTurnCold),
    ("Mou Lu Meng Hengye: one damage funds two Slashes hand limit and next Draw cold", MouLuMengHengyeNumericChecks.OneDamageFundsTwoSlashesHandLimitAndNextDrawCold),
    ("OL SP Pang Tong Guolun: direct exchange excludes Wooden Ox grain cold", OlSpPangTongGuolunWoodenOxChecks.GuolunCanExchangeHeldCardsButNotWoodenOxGrainCold),
    ("OL Dong Zhao Xianlue: continues after first gift stays in its original hand cold", OlDongZhaoXianlueRetainedGainChecks.XianlueContinuesAfterFirstGiftStaysInItsOriginalHandCold),
    ("OL SP Ma Chao Zhuiji: loaded Wooden Ox recast returns the original Slash cold", OlSpMaChaoZhuijiWoodenOxRecastChecks.ZhuijiRecastsTheLoadedTreasureAndReturnsItsOriginalSlashCold),
    ("OL Xuan Gong Zhu Zhuiji: original Play debt discards only legal equipment under Jilei cold", OlXuanGongZhuZhuijiDiscardEligibilityChecks.PaidPlayEndingDiscardsOnlyLegalEquipmentUnderJileiCold),
    ("Shanhe Source Dingxi: stores only its original second use finish cold", ShanheSourceDingxiDiscardEntryChecks.DingxiStoresOnlyItsOriginalSecondUseFinishCold),
    ("Anniversary He Yan Yachai: omits discard when Jilei blocks the only hand card cold", AnniversaryHeYanYachaiDiscardChoicesChecks.YachaiOmitsDiscardWhenJileiBlocksTheOnlyHandCardCold),
    ("Mobile Qizheng: regular accepts a real Bagua played Dodge cold", MobileQizhengBaguaResponseChecks.QizhengRegularAllowsActualBaguaPlayedDodgeCold),
    ("OL Pan Jun Guanwei: counts effective suit of an equipment conversion cold", OlPanJunGuanweiSuitChecks.GuanweiCountsTheEffectiveSuitOfAnEquipmentConversionCold),
    ("OL Qinghe Changji respects Jilei on the ending player's physical discard cold", OlQingheChangjiDiscardRestrictionChecks.ChangjiDoesNotDiscardTheTurnOwnersJileiHandCardCold),
    ("Shanhe Source Dingxi: stores original Barbarian and Arrow finishes cold", ShanheSourceDingxiDiscardEntryChecks.DingxiStoresOriginalGroupFinishesCold),
    ("OL SP Ma Chao Zhuiji: directly discards Guandu Chariot as destroyed payment cold", OlSpMaChaoZhuijiGuanduChariotChecks.ZhuijiDiscardsGuanduChariotAsItsRealDestroyedPaymentCold),
    ("OL SP Ma Chao Zhuiji: recasts Guandu Chariot as destroyed payment cold", OlSpMaChaoZhuijiGuanduChariotChecks.ZhuijiRecastsGuanduChariotAsItsRealDestroyedPaymentCold),
    ("OL Xunxian preserves the turn use with no recipient cold", OlXunxianChecks.XunxianKeepsTurnUseWhenNoRecipientCanReceiveCold),
    ("Shi Zhong Hui Sizi: both paid activations stop at the next owner turn cold", ShiZhongHuiSiziExpiryChecks.BothPaidSiziActivationsStopAtTheOwnersNextActualTurnCold),
    ("Mobile Guzheng: redirected return does not unlock the rest cold", MobileGuzhengReturnReplacementChecks.OnlyTheActualReturnToThePhaseOwnerUnlocksTheRestCold),
    ("Native draw amount: boundary Yingzi applies only to actual Draw phases cold", NativeDrawAttemptChecks.BoundaryYingziAddsOnlyToEachActualDrawPhaseCold),
    ("OL Tang Zi Xingzhao: real wound lends Xunxun and orders next actual Draw cold", OlTangZiXingzhaoWoundedOwnerChecks.RealWoundLendsXunxunAndOrdersNextActualDrawCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Baijia threshold for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesBaijiaThresholdForNextPreparationCold),
    ("Mobile Shen Guo Jia: original foreign four-card draw returns cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.HuishiReturnsOriginalForeignFourCardDrawCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Chengzhang damage for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesChengzhangDamageForNextPreparationCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Yunan prior death at next owned dying cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesYunanPriorDeathAtNextOwnedDyingCold),
    ("Anniversary Hu Zhao Midu: paid areas return original foreign native draw cold", AnniversaryHuZhaoMiduDrawChecks.PaidAreasReturnOriginalForeignDrawCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Dujiang Armor for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesDujiangArmorForNextPreparationCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Fanxiang witness for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesFanxiangWitnessForNextPreparationCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Moucuan Bing for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesMoucuanBingForNextPreparationCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Jianghuo damage before next actual turn cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesJianghuoDamageBeforeNextActualTurnCold),
    ("Mobile Shen Guo Jia: paid Huishi waives Diaoling military cards for next Preparation cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiWaivesDiaolingMilitaryCardsForNextPreparationCold),
    ("Mobile Shen Guo Jia: paid Huishi preserves accepted Choujue before general completion cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiLetsActualChoujueAcceptBeforeGeneralCompletionCold),
    ("Mobile Shen Guo Jia: paid Huishi lets Dili spend one game use across both windows cold", MobileGodGuoJiaAwakeningOverrideOwnerChecks.PaidHuishiLetsDiliConsumeOneGameUseAcrossBothWindowsCold),
    ("Mou Dian Wei Kuangzhan: real draw and native Pindian share opponents cold", MouDianWeiPindianOpponentChecks.ActualKuangzhanDrawAndNativePindianUseSameOpponentsCold),
    ("OL Pang Ji Biguo: native opponent and card menu cold", PangJiBiguoOpponentChecks.ActualBiguoSelectsNativeOpponentAndCardCold),
    ("OL SP Jia Xu Jianshu: paid gift opens recipient's native Pindian cold", OlJianshuPindianTargetChecks.PaidGiftUsesRecipientPindianTargetsCold),
    ("OL Liu Xie Mizhao: whole hand gift opens recipient Pindian cold", OlMizhaoPindianTargetChecks.WholeHandGiftOpensRecipientPindianCold),
    ("Wu Lu Kang Kegou: actual Play-start retargets original Pindian cold", WuLuKangKegouOpponentChecks.OriginalPlayStartRetargetsNativePindianCold),
    ("Anniversary Mu Shun Jinjian: actual damage source opens original Pindian cold", AnniversaryMuShunPindianTargetChecks.ActualDamageSourceOpensOriginalPindianCold),
    ("Anniversary Cui Lie Chibi: far native use opens original Pindian cold", AnniversaryCuiLiePindianTargetChecks.FarNativeUseOpensOriginalPindianCold),
    ("Anniversary Cui Lie Zijue: paid distance survives recipient start and expires at source start cold", AnniversaryCuiLiePindianTargetChecks.PaidZijueSurvivesRecipientStartAndExpiresAtSourceStartCold),
    ("Anniversary Cui Lie Zijue: declined gift returns original four-card native draw cold", AnniversaryCuiLiePindianTargetChecks.DeclinedGiftReturnsOriginalNativeDrawCold),
    ("Le Cai Yong Feibai: private sample and fallback draw keep original entities cold", LeCaiYongFeibaiDrawChecks.PrivateSampleAndFallbackDrawKeepOriginalEntitiesCold),
    ("Anniversary Cui Lie Zijue: declined gift returns actual Zenrun replacement and compensation cold", AnniversaryCuiLieZijueDrawReplacementChecks.DeclinedGiftReturnsOriginalZenrunReplacementCold),
    ("OL Qian Zhao Weifu: matching judgment Draw returns the original replacement cold", OlQianZhaoWeifuDrawChecks.MatchingJudgmentDrawReturnsOriginalZenrunReplacementCold),
    ("Anniversary Feng Xi Boyan: capped foreign native draw returns cold", AnniversaryFengXiBoyanDrawChecks.CappedForeignNativeDrawReturnsCold),
    ("Anniversary Guo Zhao Zunwei: capped owner native draw returns cold", AnniversaryGuoZhaoZunweiDrawChecks.CappedOwnerNativeDrawReturnsCold),
    ("Wu Lu Xun Ruxian: issued permission expires at next own actual start", WuLuXunRuxianTurnStartChecks.IssuedPermissionExpiresAtNextOwnActualStart),
    ("Anniversary Liu You Kannan: actual Play offers only eligible Pindian opponents cold", AnniversaryLiuYouPindianTargetChecks.ActualPlayPublishesAndRestoresOriginalPindian),
    ("Happy Diao Chan Huoxin: paid ordered private Pindian pair cold", HappyDiaoChanPindianTargetChecks.PaidHuoxinKeepsOrderedPrivatePairCold),
    ("Happy Diao Chan Huoxin: paid cost movement keeps original pair cold", HappyDiaoChanPindianTargetChecks.PaidHuoxinCostMovementKeepsOriginalPairCold),
    ("Happy Taishi Ci Powei: paid foreign Huishi awakens at actual ending with Wei cold", HappyTaishiCiPoweiHuishiChecks.PaidForeignHuishiAwakensAtActualEndingWithWeiCold),
    ("OL Guan Hai Youque: actual bait requires input and preserves its original entity cold", OlGuanHaiPindianInputChecks.RealBaitNeedsPindianInputAndKeepsItsOriginalEntityCold),
    ("OL Sun Ru Weimian: original recovery request and application return cold", SunRuWeimianRecoveryChecks.ActualWeimianReturnsFromReplacementAndOriginalApplicationCold),
    ("OL Sun Ru Chishi: foreign Ending last-hand loss keeps original Draw2 once cold", OlSunRuChishiEndingDrawChecks.ForeignEndingLastHandLossUsesOriginalDrawTwoOnceCold),
    ("Mobile Li Yan: inserted Draw consumes stack before natural Draw cold", MobileLiYanDuliangDrawChecks.InsertedDrawConsumesStackBeforeNaturalDrawCold),
    ("Native pre-Discard entry: accepted mobile Keji survives actual source loss cold", NativePreDiscardEntryOwnerChecks.AcceptedKejiSkipsFromOriginalEntryAfterRealSkillLossCold),
    ("Boundary Mobile Han Dang Jiefan: native weapon and typed draw return to original responders cold", BoundaryMobileHanDangAttackRangeAidOwnerChecks.NativeWeaponAndTypedDrawReturnToOriginalResponderRosterCold),
    ("Anniversary Jie Han Dang: Gongqi expires at the actual Play boundary cold", AnniversaryJieHanDangChecks.GongqiAllowanceUsesTheActualPlayLifetimeCold),
    ("Anniversary Hu Che Er Fuzhong: one foreign batch adds one card to next normal Draw cold", AnniversaryHuCheErFuzhongDrawChecks.OneForeignBatchAddsOneCardToNextNormalDrawCold),
    ("Anniversary Hu Che Er Fuzhong: three foreign batches retain seven after actual discard cold", AnniversaryHuCheErFuzhongDrawChecks.ThreeForeignBatchesRetainSevenAfterActualDiscardCold),
    ("OL Huo Jun Qiongshou: declared additions set actual Discard quota cold", OlHuoJunQiongshouDeclaredHandLimitChecks.DeclaredAdditionsSetActualDiscardQuotaCold),
    ("Wu Guan Yu Yixian: field Lion recovers original foreign owner cold", WuGuanYuYixianLionRecoveryChecks.FieldLionRecoversOriginalForeignOwnerCold),
    ("OL Cao Teng Yongzu: the other chooser keeps the issued card in actual Discard cold", OlCaoTengYongzuHandLimitChecks.OtherChooserKeepsTheIssuedCardInActualDiscardCold),
    ("OL Cao Teng Yongzu: first skill grant returns original SkillsChanged child cold", OlCaoTengYongzuHandLimitChecks.FirstSkillGrantReturnsOriginalSkillsChangedChildCold),
    ("OL Lu Yu Sheng Runwei: foreign draw reduces only original Discard hand limit cold", OlLuYuShengRunweiHandLimitChecks.ForeignDrawReducesOnlyOriginalDiscardHandLimitCold),
    ("Card Overseas Shi Lu Yu Sheng: native Shuanghuai guards self and repeats draws cold", CardOverseasShiLuYuShengChecks.ShuanghuaiGuardsSelfAndRepeatsDrawsCold),
    ("Elite Shi Lu Yu Sheng: Runwei reveals at most three cards and renews once", CardOverseasShiLuYuShengChecks.EliteRunweiCapsRevealAndRenewsOnce),
    ("OL Du Xi Quxi: issued holders modify actual Draw cold", OlDuXiQuxiDrawChecks.IssuedFengAndQianModifyTheirActualHoldersNormalDrawCold),
    ("OL Gao Gan Juguan: native Duel grants the next actual Draw once cold", OlGaoGanJuguanDrawChecks.NativeDuelGrantsTheNextActualDrawOnceCold),
    ("OL Du Fu Ren Shunshi: paid preparation gift funds three actual phases cold", OlDuFuRenShunshiNumericChecks.PreparationGiftFundsThreeActualPhasesCold),
    ("OL Cheng Gong Ying Kuangxiang: issued red card reduces next actual Draw cold", OlChengGongYingKuangxiangDrawChecks.OneRedGrantAffectsOnlyRecipientsNextActualDrawCold),
    ("OL Cao Xi Gangshu: draw expires on actual Draw or prior Dodge cold", OlCaoXiGangshuDrawChecks.GangshuDrawExpiresOnActualDrawOrPriorDodgeCold),
    ("OL Cao Xi Jianxuan: foreign replacement returns to the original draw cold", OlCaoXiJianxuanDrawChecks.ForeignDrawOffersZenrunOnOriginalJianxuanCold),
    ("Native Slash quota: OL boundary Jiangchi finite recast and directed Xianzhen expire cold", BoundaryJiangchiQuotaChecks.RecastAllowsTwoFiniteSlashUsesAndExpiresApartFromDirectedAllowanceCold),
    ("OL Cao Xi Gangshu: finite Slash limit admits one additional payment cold", OlCaoXiGangshuDrawChecks.GangshuSlashLimitAdmitsOneMoreNativeSlashCold),
    ("OL Cao Xi Gangshu: borrowed Haoshi counterspell expires the original grant cold", OlCaoXiGangshuForeignCounterspellChecks.GangshuExpiresWhenCaoXiCountersWithHaoshiForeignMaterialCold),
    ("Classic Wusheng: red equipment Play and Duel preserve original conversion cold", ClassicWushengResponseChecks.RedEquipmentKeepsItsClassicSourceInPlayAndDuelCold),
    ("Anniversary Shouli: foreign field mount pays original native Duel response cold", AnniversaryShouliDuelMaterialChecks.ForeignFieldMountPaysOriginalNativeDuelResponseCold),
    ("OL Xingbu: two red skips the next actual discard cold", XingbuRevealChecks.TwoRedForecastSkipsTheNextDiscardWithoutAnActualPhaseEndCold),
    ("Delayed Nullification: held Indulgence owns original counterspell payment cold", DelayedNullificationOwnerChecks.HeldIndulgenceOwnsItsNativeCounterspellPaymentCold),
    ("Shi Xiahou Ba Libing: finite attack range lasts through the original Slash cold", ShiXiahouBaLibingRangeChecks.LibingEnablesAnOrdinaryDistantSlashUntilItCompletesCold),
    ("Program invocation entry: Luxin and Jingyu preserve the original program cold", CardGame.Core.Tests.ProgramInvocationEntryChecks.LuxinInterruptsNextTrueInvocationAndJingyuCountsEachNameOnce),
    ("Mobile Guzheng: return a hand discard then take or leave the remaining phase discards", MobileGuzhengChecks.ReturnOneHandDiscardThenChooseRemainingCards),
};

var nameFilters = args.Where(argument => argument.StartsWith("--filter=", StringComparison.OrdinalIgnoreCase))
    .Select(argument => argument["--filter=".Length..].Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
if (nameFilters.Length > 0)
{
    if (nameFilters.Any(value => value.Length == 0))
    {
        Console.Error.WriteLine("A Core check filter cannot be empty.");
        return 2;
    }
    foreach (var value in nameFilters)
    {
        if (!tests.Any(test => test.Name.Contains(value, StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine($"No Core checks matched filter '{value}'.");
            return 2;
        }
    }
    tests = tests.Where(test => nameFilters.Any(value => test.Name.Contains(value, StringComparison.OrdinalIgnoreCase))).ToArray();
}

var passed = 0;
var failed = 0;
const int skipped = 0;
foreach (var (name, body) in tests)
{
    var started = System.Diagnostics.Stopwatch.GetTimestamp();
    try
    {
        body();
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    catch (Exception exception)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}");
        Console.WriteLine(exception);
    }
    finally
    {
        if (args.Contains("--verbose", StringComparer.OrdinalIgnoreCase))
            Console.WriteLine($"[TIME] {name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)} ms");
    }
}

Console.WriteLine();
Console.WriteLine($"{passed} passed, {failed} failed, {skipped} skipped ({tests.Length} total).");
return failed == 0 ? 0 : 1;

static void SnapshotHidesSecrets()
{
    var game = GameEngine.CreateStandard(new GameOptions { UseInteractiveDiscard = false, Seed = 13, HumanSeat = 0, HumanRole = Role.Lord }, StandardContentRegistry.Create());
    var snapshot = game.State;
    var self = snapshot.Players.Single(player => player.Seat == 0);
    var hiddenOpponent = snapshot.Players.First(player => player.Seat != 0 && player.Role is null);

    Equal(Role.Lord, self.Role);
    Equal(4, self.Hand.Count);
    Equal(0, hiddenOpponent.Hand.Count);
    Equal(4, hiddenOpponent.HandCount);
}

static void SnapshotHidesEngineSecrets()
{
    var game = GameEngine.CreateStandard(new GameOptions { UseInteractiveDiscard = false, Seed = 413, HumanSeat = 0, HumanRole = Role.Lord }, StandardContentRegistry.Create());
    game.DriveStart();

    Equal(413, game.Seed);
    Equal<int?>(null, game.State.Seed);
    Equal<int?>(413, game.CreateSnapshot(0, revealAll: true).Seed);
    NotNull(game.State.PendingDecision);
    Equal<PendingDecision?>(null, game.CreateSnapshot(1).PendingDecision);
    Equal<PendingDecision?>(null, game.CreateSnapshot(1, revealAll: true).PendingDecision);
    True(game.Log.All(entry => !entry.Message.Contains("413", StringComparison.Ordinal)));
}

static void SnapshotDecisionIsDefensive()
{
    GameEngine? selectedGame = null;
    for (var seed = 1; seed <= 64 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord
        }, StandardContentRegistry.Create());
        game.DriveStart();
        if (game.PendingDecision is { ValidCardIds.Count: > 0, ValidTargetSeats.Count: > 0 })
        {
            selectedGame = game;
        }
    }

    NotNull(selectedGame);
    var exposed = selectedGame!.State.PendingDecision!;
    var originalCard = exposed.ValidCardIds[0];
    var originalTarget = exposed.ValidTargetSeats[0];
    True(exposed.ValidCardIds is not int[]);
    True(exposed.ValidTargetSeats is not int[]);

    var copiedCards = exposed.ValidCardIds.ToArray();
    var copiedTargets = exposed.ValidTargetSeats.ToArray();
    copiedCards[0] = int.MaxValue;
    copiedTargets[0] = int.MaxValue;

    Equal(originalCard, selectedGame.PendingDecision!.ValidCardIds[0]);
    Equal(originalTarget, selectedGame.PendingDecision!.ValidTargetSeats[0]);
}

static void CommandRevisionBoundary()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 901,
        HumanSeat = 0,
        HumanRole = Role.Lord
    }, StandardContentRegistry.Create());

    Equal(0L, game.Revision);
    Equal(0L, game.State.Revision);

    var started = game.Submit(new StartGameCommand(ExpectedRevision: 0));
    True(started.Accepted);
    Equal<CommandError?>(null, started.Error);
    Equal(1L, started.Revision);
    Equal(started.Revision, started.State.Revision);
    NotNull(started.PendingDecision);
    True(started.PendingDecision!.PromptId.IsValid);
    Equal(started.Revision, started.PendingDecision.Revision);
    True(started.PendingDecision.Choices.Count > 0);
    Equal(
        started.PendingDecision.Choices.Count,
        started.PendingDecision.Choices.Select(choice => choice.Id).Distinct().Count());

    var stateBeforeStale = SnapshotJson.Serialize(game.State);
    var logCountBeforeStale = game.Log.Count;
    var movementCountBeforeStale = game.CardMovements.Count;
    var stale = game.Submit(new EndPlayPhaseCommand(
        ActorSeat: 0,
        ExpectedRevision: 0,
        PromptId: started.PendingDecision.PromptId));

    False(stale.Accepted);
    Equal(CommandErrorCode.StaleRevision, stale.Error!.Code);
    Equal(1L, game.Revision);
    Equal(stateBeforeStale, SnapshotJson.Serialize(game.State));
    Equal(logCountBeforeStale, game.Log.Count);
    Equal(movementCountBeforeStale, game.CardMovements.Count);
}

static void CommandPlayUsesExactChoice()
{
    GameEngine? selectedGame = null;
    PromptChoice? selectedChoice = null;
    LegalAction? selectedAction = null;
    for (var seed = 1; seed <= 64 && selectedChoice is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord
        }, StandardContentRegistry.Create());
        var started = game.Submit(new StartGameCommand());
        var action = game.GetHumanLegalActions().FirstOrDefault(candidate =>
            candidate.CardId is not null && candidate.TargetSeats.Count == 1 &&
            candidate.ConversionSource is null && candidate.AdditionalConversionSources is null);
        var choice = action is null ? null : started.PendingDecision?.Choices.FirstOrDefault(candidate =>
            candidate.Cards.SequenceEqual([action.CardId!.Value]) &&
            candidate.Targets.SequenceEqual(action.TargetSeats) &&
            !candidate.Parameters.ContainsKey("conversion-skill-id") &&
            candidate.Parameters.GetValueOrDefault("played-card-kind") == action.PlayedCardKind?.ToString());
        if (started.Accepted && choice is not null && action is not null)
        {
            selectedGame = game;
            selectedChoice = choice;
            selectedAction = action;
        }
    }

    NotNull(selectedGame);
    NotNull(selectedChoice);
    NotNull(selectedAction);
    var pending = selectedGame!.PendingDecision!;
    var before = SnapshotJson.Serialize(selectedGame.State);
    var revisionBefore = selectedGame.Revision;
    var card = selectedChoice!.Cards.Single();
    var target = selectedChoice.Targets.Single();

    var malformed = selectedGame.Submit(new PlayCardCommand(
        ActorSeat: 0,
        CardId: card,
        TargetSeats: [int.MaxValue],
        ExpectedRevision: revisionBefore,
        PromptId: pending.PromptId,
        PlayedCardKind: selectedAction!.PlayedCardKind,
        TargetCardId: selectedAction.TargetCardId));
    if (malformed.Accepted) throw new InvalidOperationException("An unpublished target was accepted.");
    Equal(CommandErrorCode.InvalidTarget, malformed.Error!.Code);
    Equal(revisionBefore, selectedGame.Revision);
    Equal(before, SnapshotJson.Serialize(selectedGame.State));

    var accepted = selectedGame.Submit(new PlayCardCommand(
        ActorSeat: 0,
        CardId: card,
        TargetSeats: [target],
        ExpectedRevision: revisionBefore,
        PromptId: pending.PromptId,
        PlayedCardKind: selectedAction!.PlayedCardKind,
        TargetCardId: selectedAction.TargetCardId));
    if (!accepted.Accepted) throw new InvalidOperationException(
        accepted.Error?.Message ?? "The exact published play action was rejected.");
    Equal(revisionBefore + 1, selectedGame.Revision);
    ResolveNullificationWindowForTest(selectedGame);
    if (!selectedGame!.Events.Any(item => item.Payload is CardUseDeclaredEvent declared &&
            declared.CardId == card))
        throw new InvalidOperationException("The accepted exact choice did not declare its physical card use.");
}

static void CommandPromptAnswerBoundary()
{
    GameEngine? selectedGame = null;
    for (var seed = 1; seed <= 4_096 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 150
        }, StandardContentRegistry.Create());
        var result = game.Submit(new StartGameCommand());
        var steps = 0;
        while (result.Accepted && result.State.Status != EngineStatus.Completed && steps++ < 500)
        {
            if (result.State.Status == EngineStatus.AwaitingHumanResponse)
            {
                if (result.PendingDecision?.Kind == DecisionKind.RespondDodge)
                {
                    selectedGame = game;
                    break;
                }

                var responsePrompt = result.PendingDecision!;
                var declineResponse = responsePrompt.Choices.Last();
                result = game.Submit(new AnswerPromptCommand(
                    0,
                    responsePrompt.PromptId,
                    declineResponse.Id,
                    game.Revision));
                continue;
            }

            if (result.State.Status == EngineStatus.AwaitingHumanDying)
            {
                var dyingPrompt = result.PendingDecision!;
                var letDieChoice = dyingPrompt.Choices.Single(choice =>
                    choice.Parameters["response"] == "let-die");
                result = game.Submit(new AnswerPromptCommand(
                    0,
                    dyingPrompt.PromptId,
                    letDieChoice.Id,
                    game.Revision));
                continue;
            }

            if (result.State.Status == EngineStatus.AwaitingHumanCardSelection)
            {
                var harvestPrompt = result.PendingDecision!;
                var harvestChoice = harvestPrompt.Choices.First();
                result = game.Submit(new AnswerPromptCommand(
                    0,
                    harvestPrompt.PromptId,
                    harvestChoice.Id,
                    game.Revision));
                continue;
            }

            if (result.State.Status == EngineStatus.AwaitingHumanPlay)
            {
                var playPrompt = result.PendingDecision!;
                result = game.Submit(new EndPlayPhaseCommand(
                    ActorSeat: 0,
                    ExpectedRevision: game.Revision,
                    PromptId: playPrompt.PromptId));
            }
            else
            {
                result = game.Submit(new AdvanceCommand(game.Revision));
            }
        }
    }

    NotNull(selectedGame);
    var gameWithPrompt = selectedGame!;
    var prompt = gameWithPrompt.PendingDecision!;
    True(prompt.PromptId.IsValid);
    Equal(gameWithPrompt.Revision, prompt.Revision);
    True(prompt.Choices.Any(choice => choice.Parameters["response"] == "dodge"));
    var decline = prompt.Choices.Single(choice => choice.Parameters["response"] == "take-damage");
    var before = SnapshotJson.Serialize(gameWithPrompt.State);
    var revisionBefore = gameWithPrompt.Revision;

    var stale = gameWithPrompt.Submit(new AnswerPromptCommand(
        ActorSeat: 0,
        Prompt: prompt.PromptId,
        Choice: decline.Id,
        ExpectedRevision: revisionBefore - 1));
    False(stale.Accepted);
    Equal(CommandErrorCode.StaleRevision, stale.Error!.Code);
    Equal(revisionBefore, gameWithPrompt.Revision);
    Equal(before, SnapshotJson.Serialize(gameWithPrompt.State));

    var wrongPrompt = gameWithPrompt.Submit(new AnswerPromptCommand(
        ActorSeat: 0,
        Prompt: new PromptId(prompt.PromptId.Value + 1),
        Choice: decline.Id,
        ExpectedRevision: revisionBefore));
    False(wrongPrompt.Accepted);
    Equal(CommandErrorCode.InvalidPrompt, wrongPrompt.Error!.Code);
    Equal(before, SnapshotJson.Serialize(gameWithPrompt.State));

    var wrongChoice = gameWithPrompt.Submit(new AnswerPromptCommand(
        ActorSeat: 0,
        Prompt: prompt.PromptId,
        Choice: new ChoiceId("response.not-published"),
        ExpectedRevision: revisionBefore));
    False(wrongChoice.Accepted);
    Equal(CommandErrorCode.InvalidChoice, wrongChoice.Error!.Code);
    Equal(before, SnapshotJson.Serialize(gameWithPrompt.State));

    var accepted = gameWithPrompt.Submit(new AnswerPromptCommand(
        ActorSeat: 0,
        Prompt: prompt.PromptId,
        Choice: decline.Id,
        ExpectedRevision: revisionBefore));
    True(accepted.Accepted);
    Equal(revisionBefore + 1, gameWithPrompt.Revision);
    True(gameWithPrompt.PendingDecision is null ||
         gameWithPrompt.PendingDecision.PromptId != prompt.PromptId);
}

static void CommandReentryIsTyped()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 907,
        HumanSeat = 0,
        HumanRole = Role.Lord
    }, StandardContentRegistry.Create());
    CommandResult? reentry = null;
    game.LogAdded += _ => reentry ??= game.Submit(new AdvanceCommand(game.Revision));

    var result = game.Submit(new StartGameCommand());

    True(result.Accepted);
    NotNull(reentry);
    False(reentry!.Accepted);
    Equal(CommandErrorCode.ReentrantOperation, reentry.Error!.Code);
    Equal(result.Revision, game.Revision);
}

static void WinnerRules()
{
    Equal(Winner.None, GameRules.EvaluateWinner(
    [
        new(Role.Lord, true),
        new(Role.Loyalist, true),
        new(Role.Rebel, true),
        new(Role.Renegade, true)
    ]));

    Equal(Winner.LordAndLoyalists, GameRules.EvaluateWinner(
    [
        new(Role.Lord, true),
        new(Role.Loyalist, true),
        new(Role.Rebel, false),
        new(Role.Renegade, false)
    ]));

    Equal(Winner.Rebels, GameRules.EvaluateWinner(
    [
        new(Role.Lord, false),
        new(Role.Loyalist, false),
        new(Role.Rebel, true),
        new(Role.Renegade, true)
    ]));

    Equal(Winner.Renegade, GameRules.EvaluateWinner(
    [
        new(Role.Lord, false),
        new(Role.Loyalist, false),
        new(Role.Rebel, false),
        new(Role.Renegade, true)
    ]));
}

static void StandardDeckContent()
{
    var registry = StandardContentRegistry.Create();
    var definition = registry.GetDeck("standard:basic-demo");
    var game = GameEngine.CreateStandard(new GameOptions
    {
        Seed = 1,
        PlayerCount = 5,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        UseInteractiveSetup = false
    }, registry);
    var physical = game.CreateCardZoneDiagnostics();
    var expected = definition.Cards.ToDictionary(
        entry => registry.GetCard(entry.CardDefinitionId).LegacyKind!.Value,
        entry => entry.Count);
    var actual = physical.GroupBy(card => card.CardKind)
        .ToDictionary(group => group.Key, group => group.Count());

    Equal(4, definition.InitialHandSize);
    Equal(2, definition.DrawPerTurn);
    Equal(definition.Cards.Sum(entry => entry.Count), physical.Count);
    Equal(expected.Count, actual.Count);
    foreach (var (kind, count) in expected) Equal(count, actual[kind]);
    True(physical.Select(card => card.CardId).Order().SequenceEqual(
        Enumerable.Range(1, physical.Count)));
    True(game.CreateSnapshot(0, true).Players.All(player =>
        player.HandCount == definition.InitialHandSize));
}

static void StandardContentRegistryBuilds()
{
    var registry = StandardContentRegistry.Create();
    var secondRegistry = StandardContentRegistry.Create();

    Equal(1, registry.Packages.Count);
    Equal("standard", registry.Packages[0].Id);
    TrueWithMessage(!string.IsNullOrWhiteSpace(registry.ContentHash), "registry exposes a content hash");
    Equal(registry.ContentHash, secondRegistry.ContentHash);
    Equal(35, registry.Cards.Count);
    Equal(14, registry.Skills.Count);
    Equal(
        "装备至防具槽；成为普通/火/雷杀的直接目标时可选择公开判定，红色判定牌视为闪。",
        registry.GetCard("standard:bagua").Description);
    Equal("public-judgment-dodge", registry.GetCard("standard:bagua").AiTags!["response"]);
    Equal(
        "装备至武器槽；你使用杀时无视目标的防具。",
        registry.GetCard("standard:qinggang_sword").Description);
    Equal("ignore-armor", registry.GetCard("standard:qinggang_sword").AiTags!["modifier"]);
    Equal(14, registry.Generals.Count);
    Equal(1, registry.Decks.Count);
    Equal(2, registry.Modes.Count);
    Equal(CardKind.Slash, registry.GetCard("standard:slash").LegacyKind);
    Equal(CardKind.QizhengXiangsheng, registry.GetCard("mobile:qizheng-xiangsheng").LegacyKind);
    Equal(CardKind.DagongChe, registry.GetCard("anniversary:dagong-che-card").LegacyKind);
    Equal("mobile:mantian-guohai", registry.GetCard("mobile:mantian-guohai").Id);
    Equal(CardKind.MantianGuohai, registry.GetCard("mobile:mantian-guohai").LegacyKind);
    TrueWithMessage(registry.GetSkill("mobile:mantian-guohai-gift") is { Program: not null },
        "Mantian Guohai registers its native ordered-gift program alongside the card");
    Equal("standard:jianxiong", registry.Generals["standard:cao-cao"].SkillId);
    Equal("standard:wusheng", registry.Generals["standard:guan-yu"].SkillId);
    Equal("standard:longdan", registry.Generals["standard:zhao-yun"].SkillId);
    TrueWithMessage(registry.GetSkill("standard:yingzi") is
    { Program: not null },
        "current Yingzi uses the shared composition kernel");
    TrueWithMessage(registry.GetSkill("standard:yiji") is
    { Program: not null },
        "current Yiji uses the shared composition kernel");
    Equal("standard:yiji", registry.Generals["standard:guo-jia"].SkillId);
    TrueWithMessage(registry.GetSkill("standard:jieming") is
    { Program: not null },
        "current Jieming uses the shared composition kernel");
    Equal("standard:jieming", registry.Generals["standard:xun-yu"].SkillId);
    Equal("standard:yuanhu", registry.GetSkill("standard:yuanhu").Id);
    Equal("standard:yuanhu", registry.Generals["standard:demo-yuanhu"].SkillId);
    Equal("standard:ganglie", registry.GetSkill("standard:ganglie").Id);
    Equal("standard:ganglie", registry.Generals["standard:demo-ganglie"].SkillId);
    Equal("standard:guicai", registry.GetSkill("standard:guicai").Id);
    Equal("standard:guicai", registry.Generals["standard:demo-guicai"].SkillId);
    Equal(18, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:slash").Count);
    Equal(4, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:duel").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:draw_two").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:barbarian_assault").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:arrow_barrage").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:fire_attack").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:peach_garden").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:five_grains").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:dismantlement").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:snatch").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:fire_slash").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:thunder_slash").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:alcohol").Count);
    Equal(1, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:qinggang_sword").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:nullification").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:iron_chain").Count);
    Equal(2, registry.GetDeck("standard:basic-demo").Cards.Single(card =>
        card.CardDefinitionId == "standard:supply_shortage").Count);

    True(!ReferenceEquals(registry.Cards, secondRegistry.Cards));
    Throws<NotSupportedException>(() =>
        ((IDictionary<string, ContentCardDefinition>)registry.Cards).Add(
            "test:extra",
            new ContentCardDefinition("test:extra", "额外", "测试", "测试")));
}

static void ContentRegistryValidation()
{
    var skillless = new ContentGeneralDefinition("test:skillless", "无技能角色", "supporter", null);
    var skilllessRegistry = ContentRegistry.Build(new SyntheticPackage("skillless", builder => builder.AddGeneral(skillless)));
    TrueWithMessage(skilllessRegistry.Generals[skillless.Id].SkillIds.Count == 0 && skilllessRegistry.Skills.Count == 0,
        "A null primary represents zero printed skills without a synthetic skill definition.");
    Throws<ArgumentException>(() => ContentRegistry.Build(new SyntheticPackage("empty-primary",
        builder => builder.AddGeneral(skillless with { SkillId = " " }))));
    Throws<ArgumentException>(() => ContentRegistry.Build(new SyntheticPackage("orphaned-extra",
        builder => builder.AddGeneral(skillless with { AdditionalSkillIds = ["missing:skill"] }))));

    var duplicateId = new ContentCardDefinition(
        "test:duplicate", "重复", "测试", "测试");
    Throws<InvalidOperationException>(() => ContentRegistry.Build(
        new SyntheticPackage("one", builder => builder.AddCard(duplicateId)),
        new SyntheticPackage("two", builder => builder.AddCard(duplicateId))));

    Throws<InvalidOperationException>(() => ContentRegistry.Build(
        new SyntheticPackage("deck", builder => builder.AddDeck(new ContentDeckRecipe(
            "test:deck",
            "坏牌堆",
            1,
            1,
            [new ContentDeckCardCount("missing:card", 1)])))));

    Throws<InvalidOperationException>(() => ContentRegistry.Build(
        new SyntheticPackage(
            "consumer",
            _ => { },
            new PackageDependency("missing", new Version(1, 0, 0)))));

    Throws<InvalidOperationException>(() => ContentRegistry.Build(
        new SyntheticPackage(
            "cycle-a",
            _ => { },
            new PackageDependency("cycle-b", new Version(1, 0, 0))),
            new SyntheticPackage(
            "cycle-b",
            _ => { },
            new PackageDependency("cycle-a", new Version(1, 0, 0)))));

    Throws<InvalidOperationException>(() => ContentRegistry.Build(new SyntheticPackage(
        "identity-team-role",
        builder => builder.AddMode(new ContentModeDefinition(
            "identity:team-role",
            "错误身份局",
            2,
            2,
            new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1,
                [nameof(Role.TeamA)] = 1
            })))));

    Throws<InvalidOperationException>(() => ContentRegistry.Build(new SyntheticPackage(
        "national-missing-pool",
        builder => builder.AddMode(new ContentModeDefinition(
            "national:missing-pool",
            "缺少专属武将池的国战",
            4,
            4,
            new Dictionary<string, int>(),
            GeneralCandidateCount: 3,
            ModeKind: ContentModeKind.NationalWarLite,
            FactionCounts: new Dictionary<string, int>
            {
                ["wei"] = 2,
                ["shu"] = 2
            })))));

    var firstContent = ContentRegistry.Build(new SyntheticPackage(
        "hash",
        builder => builder.AddCard(new ContentCardDefinition(
            "hash:card",
            "甲",
            "测试",
            "定义一"))));
    var secondContent = ContentRegistry.Build(new SyntheticPackage(
        "hash",
        builder => builder.AddCard(new ContentCardDefinition(
            "hash:card",
            "乙",
            "测试",
            "定义二"))));
    TrueWithMessage(
        !string.Equals(firstContent.ContentHash, secondContent.ContentHash, StringComparison.Ordinal),
        "same-version package changes produce different content hashes");
}

static void InteractiveSetupPipeline()
{
    var options = new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 1_931,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        UseInteractiveSetup = true
    };
    var registry = StandardContentRegistry.Create();
    var left = GameEngine.CreateStandard(options, registry);
    var right = GameEngine.CreateStandard(options, StandardContentRegistry.Create());

    Equal(EngineStatus.NotStarted, left.State.Status);
    True(left.State.Players.All(player => player.HandCount == 0));
    True(left.State.Players.All(player => player.GeneralId == string.Empty));

    var started = left.Submit(new StartGameCommand());
    var rightStarted = right.Submit(new StartGameCommand());
    True(started.Accepted);
    True(rightStarted.Accepted);
    Equal(EngineStatus.AwaitingHumanGeneralSelection, started.State.Status);
    Equal(DecisionKind.SelectGeneral, started.PendingDecision!.Kind);
    Equal(3, started.PendingDecision.ValidContentIds.Count);
    True(started.PendingDecision.ValidContentIds.SequenceEqual(
        rightStarted.PendingDecision!.ValidContentIds));
    True(started.PendingDecision.Choices.All(choice => choice.ContentIds.Count == 1));
    True(started.PendingDecision.PromptId.IsValid);

    var otherView = left.CreateSnapshot(1);
    Equal<PendingDecision?>(null, otherView.PendingDecision);
    True(otherView.Players.All(player => player.GeneralId == string.Empty));
    var otherJson = SnapshotJson.Serialize(otherView);
    True(started.PendingDecision.ValidContentIds.All(
        candidate => !otherJson.Contains(candidate, StringComparison.Ordinal)));

    var beforeInvalid = left.Revision;
    var invalid = left.Submit(new SelectGeneralCommand(
        0,
        "standard:not-a-candidate",
        beforeInvalid,
        started.PendingDecision.PromptId));
    False(invalid.Accepted);
    Equal(CommandErrorCode.InvalidGeneral, invalid.Error!.Code);
    Equal(beforeInvalid, left.Revision);

    var choice = started.PendingDecision.Choices[0];
    var selected = left.Submit(new SelectGeneralCommand(
        0,
        choice.ContentIds.Single(),
        left.Revision,
        started.PendingDecision.PromptId));
    var rightSelected = right.Submit(new SelectGeneralCommand(
        0,
        rightStarted.PendingDecision!.Choices[0].ContentIds.Single(),
        right.Revision,
        rightStarted.PendingDecision.PromptId));

    True(selected.Accepted);
    True(rightSelected.Accepted);
    Equal(EngineStatus.AwaitingHumanPlay, selected.State.Status);
    True(selected.State.Players.Single(player => player.Seat == 0).HandCount >= 4);
    True(selected.State.Players.All(player => player.IsGeneralPublic));
    Equal(
        selected.State.Players.Count,
        selected.State.Players.Select(player => player.GeneralId)
            .Distinct(StringComparer.Ordinal)
            .Count());
    Equal(
        SnapshotJson.Serialize(left.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(right.CreateSnapshot(0, revealAll: true)));

    True(left.Events.Any(eventItem => eventItem.Payload is GeneralSelectionRequestedEvent));
    True(left.Events.Any(eventItem => eventItem.Payload is GeneralSelectedEvent));
    True(left.Events.Any(eventItem => eventItem.Payload is SetupCompletedEvent));
    var leftEvents = left.Events.Select(eventItem =>
        $"{eventItem.Sequence}|{eventItem.Payload.GetType().Name}|{eventItem.Payload}");
    var rightEvents = right.Events.Select(eventItem =>
        $"{eventItem.Sequence}|{eventItem.Payload.GetType().Name}|{eventItem.Payload}");
    True(leftEvents.SequenceEqual(rightEvents));
}

static string EventSignature(EventEnvelope eventItem) =>
    JsonSerializer.Serialize(new
    {
        eventItem.Id,
        eventItem.ParentId,
        eventItem.Sequence,
        eventItem.Revision,
        eventItem.CorrelationId,
        Payload = JsonSerializer.Serialize(eventItem.Payload, eventItem.Payload.GetType())
    });

static void CommandJournalReplay()
{
    var options = new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 808,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        UseInteractiveSetup = false,
        MaxTurns = 120
    };
    var original = GameEngine.CreateStandard(options, StandardContentRegistry.Create());
    var started = original.Submit(new StartGameCommand(original.Revision));
    TrueWithMessage(started.Accepted, "replay start accepted");
    var endedPlay = original.Submit(new EndPlayPhaseCommand(0, original.Revision));
    TrueWithMessage(endedPlay.Accepted, "replay end-play accepted");

    var journal = original.AcceptedCommands;
    Equal(2, journal.Count);
    var json = CommandJson.Serialize(journal);
    TrueWithMessage(json.Contains("\"$type\": \"start\"", StringComparison.Ordinal), "journal has command discriminator");
    var decoded = CommandJson.Deserialize(json);
    Equal(journal.Count, decoded.Count);

    var replayed = GameReplay.Replay(
        options,
        decoded,
        StandardContentRegistry.Create());
    Equal(SnapshotJson.Serialize(original.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(replayed.CreateSnapshot(0, revealAll: true)));
    TrueWithMessage(original.CardMovements.SequenceEqual(replayed.CardMovements), "replay preserves card movements");
    TrueWithMessage(
        original.Events.Select(EventSignature).SequenceEqual(replayed.Events.Select(EventSignature)),
        "replay preserves typed events");
    TrueWithMessage(
        original.AcceptedCommands.SequenceEqual(replayed.AcceptedCommands),
        "replay preserves accepted command journal");
}

static void CheckpointRestore()
{
    var options = new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 912,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        UseInteractiveSetup = true,
        MaxTurns = 120
    };
    var original = GameEngine.CreateStandard(options, StandardContentRegistry.Create());
    var started = original.Submit(new StartGameCommand(original.Revision));
    TrueWithMessage(started.Accepted, "checkpoint start accepted");
    var pending = started.PendingDecision;
    NotNull(pending);
    Equal(DecisionKind.SelectGeneral, pending!.Kind);

    var checkpoint = original.CreateCheckpoint();
    Equal(original.Revision, checkpoint.Revision);
    Equal(original.ModeId, checkpoint.ModeId);
    Equal(1, checkpoint.Commands.Count);
    TrueWithMessage(
        checkpoint.ContentPackages.SequenceEqual(["standard@" + StandardContentPackage.CurrentVersion]),
        "checkpoint records the content package signature");
    Equal(StandardContentRegistry.Create().ContentHash, checkpoint.ContentHash);

    var json = GameCheckpointJson.Serialize(checkpoint);
    TrueWithMessage(!JsonDocument.Parse(json).RootElement.TryGetProperty("RulesVersion", out _),
        "new checkpoints omit the removed rules epoch");
    TrueWithMessage(json.Contains("\"$type\": \"start\"", StringComparison.Ordinal),
        "checkpoint JSON retains command discriminators");
    var decoded = GameCheckpointJson.Deserialize(json);
    var restored = GameReplay.Restore(decoded, StandardContentRegistry.Create());

    Equal(
        SnapshotJson.Serialize(original.CreateSnapshot(0)),
        SnapshotJson.Serialize(restored.CreateSnapshot(0)));
    Equal(
        SnapshotJson.Serialize(original.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(restored.CreateSnapshot(0, revealAll: true)));
    Equal(JsonSerializer.Serialize(original.Log), JsonSerializer.Serialize(restored.Log));
    Equal(JsonSerializer.Serialize(original.AiThoughts), JsonSerializer.Serialize(restored.AiThoughts));
    Equal(JsonSerializer.Serialize(original.AiGeneralThoughts), JsonSerializer.Serialize(restored.AiGeneralThoughts));
    Equal(JsonSerializer.Serialize(original.CardMovements), JsonSerializer.Serialize(restored.CardMovements));
    TrueWithMessage(
        original.Events.Select(EventSignature).SequenceEqual(restored.Events.Select(EventSignature)),
        "checkpoint restore preserves typed events");
    TrueWithMessage(
        original.AcceptedCommands.SequenceEqual(restored.AcceptedCommands),
        "checkpoint restore preserves the command prefix");

    ThrowsFor<InvalidOperationException>(() => GameReplay.Restore(
        decoded with { ContentHash = "00BAD-CONTENT-HASH" },
        StandardContentRegistry.Create()), "a mismatched content hash");
    var legacyJson = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
    legacyJson["RulesVersion"] = int.MaxValue;
    var legacyCheckpoint = GameCheckpointJson.Deserialize(legacyJson.ToJsonString());
    var legacyRestored = GameReplay.Restore(legacyCheckpoint, StandardContentRegistry.Create());
    Equal(SnapshotJson.Serialize(restored.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(legacyRestored.CreateSnapshot(0, revealAll: true)));
    TrueWithMessage(original.Events.Select(EventSignature).SequenceEqual(legacyRestored.Events.Select(EventSignature)) &&
        !JsonDocument.Parse(GameCheckpointJson.Serialize(legacyCheckpoint)).RootElement.TryGetProperty("RulesVersion", out _),
        "legacy JSON fields are ignored on read and omitted on write without changing replay");

    var selectedGeneralId = pending.ValidContentIds.First();
    var originalSelection = original.Submit(new SelectGeneralCommand(
        0,
        selectedGeneralId,
        original.Revision,
        pending.PromptId));
    var restoredSelection = restored.Submit(new SelectGeneralCommand(
        0,
        selectedGeneralId,
        restored.Revision,
        restored.PendingDecision!.PromptId));
    TrueWithMessage(originalSelection.Accepted && restoredSelection.Accepted,
        "the restored private prompt accepts the same command");
    Equal(
        SnapshotJson.Serialize(original.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(restored.CreateSnapshot(0, revealAll: true)));
    TrueWithMessage(
        original.Events.Select(EventSignature).SequenceEqual(restored.Events.Select(EventSignature)),
        "continued checkpoint state remains deterministic");

    ThrowsFor<ArgumentNullException>(() => GameEngine.CreateStandard(options, null!),
        "a null content registry at game creation");
    ThrowsFor<ArgumentNullException>(() => GameReplay.Replay(options, checkpoint.Commands, null!),
        "a null content registry at replay");
    ThrowsFor<ArgumentNullException>(() => GameReplay.Restore(decoded, null!),
        "a null content registry at restore");

    var commandRegistry = StandardContentRegistry.Create();
    var commandDriven = GameEngine.CreateStandard(
        new GameOptions { UseInteractiveDiscard = false, Seed = 913 },
        commandRegistry);
    _ = commandDriven.DriveStart();
    var commandCheckpoint = commandDriven.CreateCheckpoint();
    Equal(SnapshotJson.Serialize(commandDriven.CreateSnapshot(0, revealAll: true)),
        SnapshotJson.Serialize(GameReplay.Restore(commandCheckpoint, commandRegistry)
            .CreateSnapshot(0, revealAll: true)));
}

static void CheckpointRejectsSameVersionContentDrift()
{
    var registry = StandardContentRegistry.Create();
    var game = GameEngine.CreateStandard(
        new GameOptions
        {
            UseInteractiveDiscard = false,
            Seed = 914,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            UseInteractiveSetup = true
        },
        registry);
    var started = game.Submit(new StartGameCommand(game.Revision));
    TrueWithMessage(started.Accepted, "content-drift checkpoint start accepted");
    var checkpoint = game.CreateCheckpoint();

    var driftedRegistry = ContentRegistry.Build(new ModifiedStandardContentPackage());
    Equal(
        checkpoint.ContentPackages.Single(),
        $"{driftedRegistry.Packages.Single().Id}@{driftedRegistry.Packages.Single().Version}");
    TrueWithMessage(
        !string.Equals(checkpoint.ContentHash, driftedRegistry.ContentHash, StringComparison.Ordinal),
        "same-version standard content drift changes the registry hash");
    Throws<InvalidOperationException>(() => GameReplay.Restore(checkpoint, driftedRegistry));
}

static void InitialDealCardZones()
{
    var game = GameEngine.CreateStandard(new GameOptions { UseInteractiveDiscard = false, Seed = 211 }, StandardContentRegistry.Create());
    var cards = game.CreateCardZoneDiagnostics();

    Equal(90, cards.Count);
    Equal(90, cards.Select(card => card.CardId).Distinct().Count());
    Equal(58, cards.Count(card => card.Location == CardLocation.DrawPile));
    Equal(0, cards.Count(card => card.Location == CardLocation.Processing));
    Equal(0, cards.Count(card => card.Location == CardLocation.DiscardPile));

    for (var seat = 0; seat < 8; seat++)
    {
        Equal(4, cards.Count(card => card.Location == CardLocation.Hand(seat)));
    }

    Equal(32, game.CardMovements.Count);
    for (var index = 0; index < game.CardMovements.Count; index++)
    {
        var movement = game.CardMovements[index];
        Equal(index + 1, movement.Sequence);
        Equal(CardLocation.DrawPile, movement.From);
        Equal(CardLocation.Hand(index % 8), movement.To);
        Equal(CardMoveReasons.InitialDeal, movement.Reason);
    }
}

static void InvalidCardMovesAreAtomic()
{
    var store = new CardZoneStore(playerCount: 2);
    store.LoadInitialDeck(
    [
        new Card(1, CardKind.Slash, Suit.Spade, 7),
        new Card(2, CardKind.Dodge, Suit.Heart, 2),
        new Card(3, CardKind.Peach, Suit.Diamond, 3)
    ]);

    var beforeInvalidTarget = store.CreateDiagnostics();
    Throws<ArgumentOutOfRangeException>(() =>
        store.Move(1, CardLocation.DrawPile, CardLocation.Hand(99)));
    True(beforeInvalidTarget.SequenceEqual(store.CreateDiagnostics()));

    store.Move(1, CardLocation.DrawPile, CardLocation.Hand(0));
    var beforeInvalidBatch = store.CreateDiagnostics();
    Throws<InvalidOperationException>(() =>
        store.MoveMany([2, 1], CardLocation.DrawPile, CardLocation.Hand(1)));
    True(beforeInvalidBatch.SequenceEqual(store.CreateDiagnostics()));
    True(store.CardsAt(CardLocation.DrawPile) is not List<Card>);
}

static void SlashAndDodgeProcessing()
{
    GameEngine? selectedGame = null;
    for (var seed = 1; seed <= 128 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 150
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        if (HasSkill(game, "standard:yuanhu"))
        {
            continue;
        }

        var decisions = 0;
        while (result.Status != EngineStatus.Completed && decisions++ < 400)
        {
            if (result.Status == EngineStatus.AwaitingHumanResponse)
            {
                var processingCards = game.CreateCardZoneDiagnostics()
                    .Where(card => card.Location == CardLocation.Processing)
                    .ToArray();
                if (result.PendingDecision is
                    { Kind: DecisionKind.RespondDodge, IncomingCard: CardKind.Slash } &&
                    processingCards.Length == 1 &&
                    processingCards[0].CardKind == CardKind.Slash)
                {
                    selectedGame = game;
                    break;
                }

                result = result.PendingDecision?.Kind == DecisionKind.RespondDodge
                    ? game.DriveHumanRespond(useDodge: false)
                    : game.DriveHumanRespondSlash(useSlash: false);
                continue;
            }

            if (result.Status == EngineStatus.AwaitingHumanDying)
            {
                result = game.DriveHumanRespondDying(usePeach: false);
                continue;
            }

            if (result.Status == EngineStatus.AwaitingHumanCardSelection)
            {
                result = ResolveFirstHarvestChoice(game);
                continue;
            }

            result = result.Status == EngineStatus.AwaitingHumanPlay
                ? game.DriveHumanEndPlay()
                : game.DriveAdvanceOneStep();
        }
    }

    NotNull(selectedGame);
    var pendingGame = selectedGame!;
    var before = pendingGame.State;
    Equal(1, before.ProcessingCardCount);
    var slash = pendingGame.CreateCardZoneDiagnostics()
        .Single(card => card.Location == CardLocation.Processing);
    Equal(CardKind.Slash, slash.CardKind);

    var dodgeId = before.Players.Single(player => player.Seat == 0).Hand
        .First(card => card.Kind == CardKind.Dodge).Id;
    var after = pendingGame.DriveHumanRespond(useDodge: true, advanceToHumanBoundary: false);
    Equal(0, after.State.ProcessingCardCount);
    AssertCardInventory(pendingGame);

    True(pendingGame.CardMovements.Any(movement =>
        movement.CardId == slash.CardId &&
        movement.From.Zone == CardZoneKind.Hand &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.Use));
    True(pendingGame.CardMovements.Any(movement =>
        movement.CardId == slash.CardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.UseFinished));
    True(pendingGame.CardMovements.Any(movement =>
        movement.CardId == dodgeId &&
        movement.From == CardLocation.Hand(0) &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.Respond));
    True(pendingGame.CardMovements.Any(movement =>
        movement.CardId == dodgeId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.ResponseFinished));
}

static void CardInventoryConservation()
{
    // Fixed, previously verified matches retain inventory assertions at every
    // boundary. Specific movement and nested-window cases have focused fixtures.
    foreach (var seed in new[] { 1, 7, 13 })
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 100
        }, StandardContentRegistry.Create());
        game.StateChanged += AssertPublishedCardTotal;

        var result = game.DriveStart();
        AssertCardInventory(game);
        var steps = 0;
        while (result.Status != EngineStatus.Completed && steps++ < 800)
        {
            if (game.PendingDecision?.Kind == DecisionKind.ProgramTrigger)
            {
                result = ResolveIncidentalProgramTrigger(game);
            }
            else if (result.Status == EngineStatus.AwaitingHumanPlay)
            {
                var action = game.GetHumanLegalActions()
                    .FirstOrDefault(candidate => candidate.Kind != LegalActionKind.EndPlay &&
                        candidate.CardId is not null);
                result = action is null
                    ? game.DriveHumanEndPlay(advanceToHumanBoundary: false)
                    : action.Kind == LegalActionKind.Recast
                        ? game.Submit(new RecastCardCommand(0, action.CardId!.Value, game.Revision, game.PendingDecision!.PromptId)).Result
                    : DrivePublishedPlayAction(game, action);
            }
            else if (result.Status == EngineStatus.AwaitingHumanResponse)
            {
                result = game.PendingDecision?.Kind == DecisionKind.RespondSlash
                    ? game.DriveHumanRespondSlash(useSlash: true, advanceToHumanBoundary: false)
                    : game.DriveHumanRespond(useDodge: true, advanceToHumanBoundary: false);
            }
            else if (result.Status == EngineStatus.AwaitingHumanDying)
            {
                result = game.DriveHumanRespondDying(usePeach: false, advanceToHumanBoundary: false);
            }
            else if (result.Status == EngineStatus.AwaitingHumanCardSelection)
            {
                result = ResolveFirstHarvestChoice(game);
            }
            else
            {
                result = game.DriveAdvanceOneStep();
            }

            AssertCardInventory(game);
        }

        TrueWithMessage(result.Status == EngineStatus.Completed && steps < 800,
            $"seed {seed} did not complete the inventory match within {steps} steps");
    }
}

static void ObserversRunPostCommit()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 331,
        HumanSeat = 0,
        HumanRole = Role.Lord
    }, StandardContentRegistry.Create());
    var observedStatuses = new List<EngineStatus>();
    var publishedSnapshots = new List<GameSnapshot>();
    game.LogAdded += _ => observedStatuses.Add(game.State.Status);
    game.CardMoved += _ => observedStatuses.Add(game.State.Status);
    game.StateChanged += snapshot => publishedSnapshots.Add(snapshot);

    var result = game.DriveStart();

    Equal(EngineStatus.AwaitingHumanPlay, result.Status);
    True(observedStatuses.Count > 0);
    True(observedStatuses.All(status => status == EngineStatus.AwaitingHumanPlay));
    Equal(1, publishedSnapshots.Count);
    Equal(SnapshotJson.Serialize(result.State), SnapshotJson.Serialize(publishedSnapshots[0]));
}

static void TypedEventStream()
{
    var options = new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 929,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        MaxTurns = 80
    };
    var left = GameEngine.CreateStandard(options, StandardContentRegistry.Create());
    var right = GameEngine.CreateStandard(options, StandardContentRegistry.Create());
    var observedStatuses = new List<EngineStatus>();
    left.EventCommitted += _ => observedStatuses.Add(left.State.Status);

    var leftResult = left.DriveStart();
    var rightResult = right.DriveStart();

    True(left.Events.Count > 0);
    True(left.Events[0].Payload is GameStartedEvent started && started.PlayerCount == 8);
    Equal(left.Events.Count, left.Events.Select(eventItem => eventItem.Id).Distinct().Count());
    True(left.Events.Select(eventItem => eventItem.Sequence)
        .SequenceEqual(Enumerable.Range(1, left.Events.Count).Select(value => (long)value)));
    True(left.Events.All(eventItem => eventItem.Revision == left.Revision));
    True(left.Events.Any(eventItem => eventItem.Payload is CardMovedEvent));
    True(left.Events.Any(eventItem => eventItem.Payload is TurnStartedEvent));
    True(observedStatuses.Count > 0);
    True(observedStatuses.All(status => status == leftResult.Status));
    True(!left.SerializeState().Contains("Events", StringComparison.Ordinal));

    var leftSignature = left.Events.Select(eventItem =>
        $"{eventItem.Sequence}|{eventItem.Payload.GetType().Name}|{eventItem.Payload}");
    var rightSignature = right.Events.Select(eventItem =>
        $"{eventItem.Sequence}|{eventItem.Payload.GetType().Name}|{eventItem.Payload}");
    True(leftSignature.SequenceEqual(rightSignature));
    Equal(leftResult.Revision, rightResult.Revision);
}

static void ResolutionFrameStack()
{
    GameEngine? selectedGame = null;
    EngineRunResult result = null!;
    for (var seed = 1; seed <= 128 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 150
        }, StandardContentRegistry.Create());
        result = game.DriveStart();
        if (HasSkill(game, "standard:yuanhu"))
        {
            continue;
        }

        var steps = 0;
        while (result.Status != EngineStatus.Completed && steps++ < 500)
        {
            if (game.PendingDecision?.Kind == DecisionKind.ProgramTrigger)
            {
                result = ResolveIncidentalProgramTrigger(game);
                continue;
            }
            if (result.Status == EngineStatus.AwaitingHumanResponse)
            {
                var processingCards = game.CreateCardZoneDiagnostics()
                    .Where(card => card.Location == CardLocation.Processing)
                    .ToArray();
                if (result.PendingDecision is
                    { Kind: DecisionKind.RespondDodge, IncomingCard: CardKind.Slash } &&
                    processingCards.Length == 1 &&
                    processingCards[0].CardKind == CardKind.Slash)
                {
                    selectedGame = game;
                    break;
                }

                result = result.PendingDecision?.Kind == DecisionKind.RespondDodge
                    ? game.DriveHumanRespond(useDodge: false)
                    : game.DriveHumanRespondSlash(useSlash: false);
                continue;
            }

            result = result.Status switch
            {
                EngineStatus.AwaitingHumanPlay => game.DriveHumanEndPlay(),
                EngineStatus.AwaitingHumanDying => game.DriveHumanRespondDying(usePeach: false),
                EngineStatus.AwaitingHumanCardSelection => ResolveFirstHarvestChoice(game),
                _ => game.DriveAdvanceOneStep()
            };
        }
    }

    NotNull(selectedGame);
    var gameWithResolution = selectedGame!;
    Equal(2, gameWithResolution.ResolutionStack.Count);
    RuntimeFrameStoreChecks.VerifyBoundaries(gameWithResolution);
    var originalResolutionId = gameWithResolution.ResolutionStack[0].Id;
    TrueWithMessage(gameWithResolution.ResolutionStack[0] is CardUseFrame cardUse &&
         cardUse.Step == ResolutionFrameStep.AwaitingResponse,
         $"card frame: {gameWithResolution.ResolutionStack[0]}");
    TrueWithMessage(gameWithResolution.ResolutionStack[1] is ResponseWindowFrame responseWindow &&
         responseWindow.ParentFrameId == gameWithResolution.ResolutionStack[0].Id,
         $"response frame: {gameWithResolution.ResolutionStack[1]}");
    var serializedStack = JsonSerializer.Serialize(gameWithResolution.ResolutionStack);
    TrueWithMessage(serializedStack.Contains("response-window", StringComparison.Ordinal), "response-window serialized");
    TrueWithMessage(!gameWithResolution.SerializeState().Contains("ResolutionStack", StringComparison.Ordinal), "frame stack omitted from public state");

    var prompt = gameWithResolution.PendingDecision!;
    var decline = prompt.Choices.Single(choice => choice.Parameters["response"] == "take-damage");
    var accepted = gameWithResolution.Submit(new AnswerPromptCommand(
        0,
        prompt.PromptId,
        decline.Id,
        gameWithResolution.Revision));
    TrueWithMessage(accepted.Accepted, "decline accepted");
    for (var step = 0; step < 32 &&
         gameWithResolution.ResolutionStack.Any(frame => frame.Id == originalResolutionId); step++)
    {
        if (gameWithResolution.PendingDecision?.Kind == DecisionKind.ProgramTrigger)
        {
            _ = ResolveIncidentalProgramTrigger(gameWithResolution);
        }
        else
        {
            _ = gameWithResolution.DriveAdvanceOneStep();
        }
    }
    TrueWithMessage(gameWithResolution.ResolutionStack.All(frame => frame.Id != originalResolutionId), "original resolution released");
    TrueWithMessage(gameWithResolution.Events.Any(eventItem => eventItem.Payload is CardUseDeclaredEvent), "card use declared");
    TrueWithMessage(gameWithResolution.Events.Any(eventItem => eventItem.Payload is DamageRequestedEvent), "damage requested");
    TrueWithMessage(gameWithResolution.Events.Any(eventItem => eventItem.Payload is AfterDamageEvent), "after damage");
    TrueWithMessage(gameWithResolution.Events.Any(eventItem => eventItem.Payload is CardUseFinishedEvent), "card use finished");
}

static void DuelResponseFlow()
{
    GameEngine? selectedGame = null;
    PendingDecision? duelPrompt = null;
    for (var seed = 1; seed <= 512 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 220
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        var steps = 0;
        while (result.Status != EngineStatus.Completed && steps++ < 2_500)
        {
            if (game.PendingDecision?.Kind == DecisionKind.ProgramTrigger)
            {
                result = ResolveIncidentalProgramTrigger(game);
                continue;
            }
            if (result.Status == EngineStatus.AwaitingHumanPlay)
            {
                var duel = game.GetHumanLegalActions()
                    .FirstOrDefault(action => action.Kind == LegalActionKind.Duel);
                result = duel is null
                    ? game.DriveHumanEndPlay(advanceToHumanBoundary: false)
                    : game.DriveHumanPlay(duel.CardId!.Value, duel.TargetSeat, advanceToHumanBoundary: false);
                continue;
            }

            if (result.Status == EngineStatus.AwaitingHumanResponse)
            {
                if (game.PendingDecision is
                    { Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel })
                {
                    selectedGame = game;
                    duelPrompt = game.PendingDecision;
                    break;
                }

                result = game.DriveHumanRespond(useDodge: false, advanceToHumanBoundary: false);
                continue;
            }

            result = result.Status == EngineStatus.AwaitingHumanDying
                ? game.DriveHumanRespondDying(usePeach: false, advanceToHumanBoundary: false)
                : result.Status == EngineStatus.AwaitingHumanCardSelection
                    ? ResolveFirstHarvestChoice(game)
                : game.DriveAdvanceOneStep();
        }
    }

    if (selectedGame is null || duelPrompt is null)
    {
        throw new InvalidOperationException("No deterministic Duel Slash-response prompt was found.");
    }

    var gameWithDuel = selectedGame!;
    var prompt = duelPrompt!;
    Equal(DecisionKind.RespondSlash, prompt.Kind);
    Equal(CardKind.Duel, prompt.IncomingCard);
    Equal(CardKind.Slash, prompt.RequiredCardKind);
    TrueWithMessage(prompt.Choices.Any(choice => choice.Parameters["response"] == "slash"), "duel Slash choice");
    TrueWithMessage(gameWithDuel.ResolutionStack[^1] is ResponseWindowFrame response &&
         response.IncomingCard == CardKind.Duel &&
         response.RequiredCardKind == CardKind.Slash, "duel response frame");
    var duelFrame = gameWithDuel.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Duel);
    var otherViewer = gameWithDuel.CreateSnapshot(1);
    Equal<PendingDecision?>(null, otherViewer.PendingDecision);

    var beforeInvalid = gameWithDuel.SerializeState();
    var invalid = gameWithDuel.Submit(new AnswerPromptCommand(
        0,
        prompt.PromptId,
        new ChoiceId("respond.slash.fake"),
        gameWithDuel.Revision));
    TrueWithMessage(!invalid.Accepted, "invalid Duel response rejected");
    Equal(CommandErrorCode.InvalidChoice, invalid.Error!.Code);
    Equal(beforeInvalid, gameWithDuel.SerializeState());

    var slashChoice = prompt.Choices.First(choice => choice.Parameters["response"] == "slash");
    var accepted = gameWithDuel.Submit(new AnswerPromptCommand(
        0,
        prompt.PromptId,
        slashChoice.Id,
        gameWithDuel.Revision));
    TrueWithMessage(accepted.Accepted, "Duel Slash response accepted");
    TrueWithMessage(gameWithDuel.Events.Any(eventItem =>
        eventItem.Payload is DuelResponseEvent response &&
        response.ResolutionId == duelFrame.Id &&
        response.ResponderSeat == 0 &&
        response.UsedSlash), "Duel Slash response event");

    var resultAfterResponse = accepted.Result;
    var stepsAfterResponse = 0;
    while (!gameWithDuel.Events.Any(eventItem =>
               eventItem.Payload is CardUseFinishedEvent finished &&
               finished.ResolutionId == duelFrame.Id) &&
           resultAfterResponse.Status != EngineStatus.Completed &&
           stepsAfterResponse++ < 2_500)
    {
        if (resultAfterResponse.Status == EngineStatus.AwaitingHumanPlay)
        {
            resultAfterResponse = gameWithDuel.DriveHumanEndPlay(advanceToHumanBoundary: false);
        }
        else if (resultAfterResponse.Status == EngineStatus.AwaitingHumanResponse)
        {
            resultAfterResponse = gameWithDuel.PendingDecision?.Kind == DecisionKind.RespondSlash
                ? gameWithDuel.DriveHumanRespondSlash(useSlash: false, advanceToHumanBoundary: false)
                : gameWithDuel.DriveHumanRespond(useDodge: false, advanceToHumanBoundary: false);
        }
        else if (resultAfterResponse.Status == EngineStatus.AwaitingHumanDying)
        {
            resultAfterResponse = gameWithDuel.DriveHumanRespondDying(usePeach: false, advanceToHumanBoundary: false);
        }
        else if (resultAfterResponse.Status == EngineStatus.AwaitingHumanCardSelection)
        {
            resultAfterResponse = ResolveFirstHarvestChoice(gameWithDuel);
        }
        else
        {
            resultAfterResponse = gameWithDuel.DriveAdvanceOneStep();
        }
    }

    TrueWithMessage(gameWithDuel.Events.Any(eventItem =>
        eventItem.Payload is DuelResponseEvent response &&
        response.ResolutionId == duelFrame.Id &&
        !response.UsedSlash), "Duel pass event");
    TrueWithMessage(gameWithDuel.Events.Any(eventItem =>
        eventItem.Payload is DamageRequestedEvent damage &&
        damage.ResolutionId != 0 &&
        damage.SourceCard == CardKind.Duel), "Duel damage event");
    TrueWithMessage(gameWithDuel.Events.Any(eventItem =>
        eventItem.Payload is CardUseFinishedEvent finished &&
        finished.ResolutionId == duelFrame.Id &&
        finished.CardKind == CardKind.Duel), "Duel finished event");
    TrueWithMessage(
        gameWithDuel.ResolutionStack.All(frame => frame.Id != duelFrame.Id),
        $"Duel frame completed (count={gameWithDuel.ResolutionStack.Count}, status={gameWithDuel.State.Status}, pending={gameWithDuel.PendingDecision?.Kind})");
    Equal(
        CardLocation.DiscardPile,
        gameWithDuel.CreateCardZoneDiagnostics()
            .Single(card => card.CardId == duelFrame.CardId)
            .Location);
}

static void NullificationFlow()
{
    GameEngine? aiGame = null;
    for (var seed = 1; seed <= 128 && aiGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = -1,
            HumanRole = null,
            MaxTurns = 250
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        if (result.Status == EngineStatus.Completed &&
            game.Events.Any(eventItem => eventItem.Payload is NullificationRespondedEvent))
        {
            aiGame = game;
        }
    }

    NotNull(aiGame);
    var resolvedGame = aiGame!;
    var responses = resolvedGame.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<NullificationRespondedEvent>()
        .ToArray();
    True(responses.Length > 0);
    var resolvedEffects = resolvedGame.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<NullificationResolvedEvent>()
        .ToArray();
    True(resolvedEffects.Any(effect => effect.EffectNullified));
    foreach (var responseGroup in responses.GroupBy(response =>
                 (response.ResolutionId, response.EffectCardId, response.WindowFrameId)))
    {
        var ordered = responseGroup.OrderBy(response => response.ChainDepth).ToArray();
        var resolved = resolvedEffects.Single(effect =>
            effect.ResolutionId == responseGroup.Key.ResolutionId &&
            effect.EffectCardId == responseGroup.Key.EffectCardId && effect.WindowFrameId == responseGroup.Key.WindowFrameId);
        Equal(ordered.Length, resolved.ChainDepth);
        Equal(ordered.Length % 2 == 1, resolved.EffectNullified);
        True(ordered.Select(response => response.ChainDepth)
            .SequenceEqual(Enumerable.Range(1, ordered.Length)));
        foreach (var response in ordered)
        {
            True(resolvedGame.CardMovements.Any(movement =>
                movement.CardId == response.NullificationCardId &&
                movement.From == CardLocation.Hand(response.ResponderSeat) &&
                movement.To == CardLocation.Processing &&
                movement.Reason == CardMoveReasons.Nullification));
            True(resolvedGame.CardMovements.Any(movement =>
                movement.CardId == response.NullificationCardId &&
                movement.From == CardLocation.Processing &&
                movement.To == CardLocation.DiscardPile &&
                movement.Reason == CardMoveReasons.NullificationFinished));
        }
    }
    AssertCardInventory(resolvedGame);

    GameEngine? humanGame = null;
    PendingDecision? humanPrompt = null;
    for (var seed = 1; seed <= 8_192 && humanGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 180
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        if (result.Status != EngineStatus.AwaitingHumanPlay)
        {
            continue;
        }

        var action = game.GetHumanLegalActions().FirstOrDefault(candidate =>
            candidate.Kind is LegalActionKind.DrawTwo or
                LegalActionKind.BarbarianAssault or
                LegalActionKind.ArrowBarrage or
                LegalActionKind.PeachGarden or
                LegalActionKind.FiveGrains or
                LegalActionKind.Dismantlement or
                LegalActionKind.Snatch or
                LegalActionKind.FireAttack or
                LegalActionKind.Duel);
        if (action is null)
        {
            continue;
        }

        _ = game.DriveHumanPlay(
            action.CardId!.Value,
            action.TargetSeat,
            advanceToHumanBoundary: false,
            targetCardId: action.TargetCardId);
        for (var step = 0; step < 256; step++)
        {
            if (game.PendingDecision?.Kind == DecisionKind.Nullification)
            {
                humanGame = game;
                humanPrompt = game.PendingDecision;
                break;
            }

            if (!game.ResolutionStack.Any(frame => frame is NullificationWindowFrame))
            {
                break;
            }

            game.DriveAdvanceOneStep();
        }
    }

    NotNull(humanGame);
    NotNull(humanPrompt);
    var privateGame = humanGame!;
    var privatePrompt = humanPrompt!;
    Equal(DecisionKind.Nullification, privatePrompt.Kind);
    Equal(CardKind.Nullification, privatePrompt.RequiredCardKind);
    True(privatePrompt.ValidCardIds.Count > 0);
    True(privatePrompt.Choices.Any(choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification"));
    Equal<PendingDecision?>(null, privateGame.CreateSnapshot(1).PendingDecision);
    var window = privateGame.ResolutionStack.OfType<NullificationWindowFrame>().Single();
    Equal(privatePrompt.IncomingCard, window.EffectCardKind);
    Equal(privatePrompt.SourceSeat, window.SourceSeat);
    True(JsonSerializer.Serialize(privateGame.ResolutionStack)
        .Contains("nullification-window", StringComparison.Ordinal));

    var beforeInvalid = privateGame.SerializeState();
    var invalid = privateGame.Submit(new AnswerPromptCommand(
        0,
        privatePrompt.PromptId,
        new ChoiceId("nullification.fake"),
        privateGame.Revision));
    False(invalid.Accepted);
    Equal(CommandErrorCode.InvalidChoice, invalid.Error!.Code);
    Equal(beforeInvalid, privateGame.SerializeState());

    var useChoice = privatePrompt.Choices.First(choice =>
        choice.Parameters.GetValueOrDefault("response") == "nullification");
    var usedCardId = useChoice.Cards.Single();
    var accepted = privateGame.Submit(new AnswerPromptCommand(
        0,
        privatePrompt.PromptId,
        useChoice.Id,
        privateGame.Revision));
    True(accepted.Accepted);
    ResolveNullificationWindowForTest(privateGame);
    True(privateGame.Events.Any(eventItem =>
        eventItem.Payload is NullificationRespondedEvent response &&
        response.ResponderSeat == 0 &&
        response.NullificationCardId == usedCardId));
    False(SnapshotJson.Serialize(privateGame.CreateSnapshot(1))
        .Contains($"\"Id\": {usedCardId},", StringComparison.Ordinal));
    AssertCardInventory(privateGame);
}

static void PeachGardenFlow()
{
    GameEngine? selectedGame = null;
    LegalAction? selectedGarden = null;
    CardUseFrame? groupFrame = null;
    var injuredSeat = -1;

    for (var seed = 1; seed <= 512 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 180
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        var garden = game.GetHumanLegalActions()
            .FirstOrDefault(candidate => candidate.Kind == LegalActionKind.PeachGarden);
        var slash = game.GetHumanLegalActions()
            .FirstOrDefault(candidate =>
                candidate.Kind == LegalActionKind.Slash &&
                candidate.TargetSeat is { } targetSeat &&
                !game.CreateSnapshot(targetSeat).Players.Single(player => player.Seat == targetSeat).Hand
                    .Any(card => card.Kind == CardKind.Dodge));
        if (result.Status != EngineStatus.AwaitingHumanPlay || garden is null || slash is null)
        {
            continue;
        }

        var targetSeatForTest = slash.TargetSeat!.Value;
        game.DriveHumanPlay(slash.CardId!.Value, targetSeatForTest, advanceToHumanBoundary: false);
        ResolveNullificationWindowForTest(game);
        var targetAfterSlash = game.State.Players.Single(player => player.Seat == targetSeatForTest);
        if (targetAfterSlash.Hp != targetAfterSlash.MaxHp - 1)
        {
            continue;
        }

        result = game.DriveAdvanceOneStep();
        garden = game.GetHumanLegalActions()
            .FirstOrDefault(candidate => candidate.Kind == LegalActionKind.PeachGarden);
        if (result.Status != EngineStatus.AwaitingHumanPlay || garden is null)
        {
            continue;
        }

        game.DriveHumanPlay(garden.CardId!.Value, null, advanceToHumanBoundary: false);
        ResolveNullificationWindowForTest(game);
        var currentFrame = game.ResolutionStack.OfType<CardUseFrame>()
            .SingleOrDefault(frame => frame.CardKind == CardKind.PeachGarden);
        if (currentFrame is not null &&
            currentFrame.TargetIndex == 0 &&
            currentFrame.TargetSeats.Count == 8 &&
            game.State.ProcessingCardCount == 1)
        {
            selectedGame = game;
            selectedGarden = garden;
            groupFrame = currentFrame;
            injuredSeat = targetSeatForTest;
        }
    }

    if (selectedGame is null || selectedGarden is null || groupFrame is null || injuredSeat < 0)
    {
        throw new InvalidOperationException("No deterministic PeachGarden recovery boundary was found.");
    }

    var gameWithGarden = selectedGame!;
    var frame = groupFrame!;
    Equal(8, frame.TargetSeats.Count);
    Equal(0, frame.TargetIndex);
    Equal(1, gameWithGarden.State.ProcessingCardCount);
    Equal<PendingDecision?>(null, gameWithGarden.State.PendingDecision);
    Equal<PendingDecision?>(null, gameWithGarden.CreateSnapshot(injuredSeat).PendingDecision);
    True(!gameWithGarden.SerializeState().Contains("ResolutionStack", StringComparison.Ordinal));
    TrueWithMessage(
        gameWithGarden.ResolutionStack[^1] is CardUseFrame cardUse &&
        cardUse.CardKind == CardKind.PeachGarden &&
        cardUse.TargetIndex == 0,
        "PeachGarden card-use frame is paused before the first target");

    var firstStep = gameWithGarden.DriveAdvanceOneStep();
    firstStep = ResolveNullificationWindowForTest(gameWithGarden, firstStep);
    if (gameWithGarden.ResolutionStack.OfType<CardUseFrame>().Single().TargetIndex == 0)
        firstStep = gameWithGarden.DriveAdvanceOneStep();
    Equal(EngineStatus.Running, firstStep.Status);
    TrueWithMessage(
        gameWithGarden.ResolutionStack.OfType<CardUseFrame>().Single().TargetIndex == 1,
        "PeachGarden advances one target per recovery step after that target's counterspell window");
    Equal(1, gameWithGarden.State.ProcessingCardCount);

    True(gameWithGarden.Events.Any(eventItem =>
        eventItem.Payload is GroupCardUsedEvent used &&
        used.ResolutionId == frame.Id &&
        used.CardKind == CardKind.PeachGarden &&
        used.TargetSeats.SequenceEqual(frame.TargetSeats)));

    var steps = 0;
    while (!gameWithGarden.Events.Any(eventItem =>
               eventItem.Payload is CardUseFinishedEvent finished &&
               finished.ResolutionId == frame.Id) &&
           steps++ < 100)
    {
        gameWithGarden.DriveAdvanceOneStep();
        ResolveNullificationWindowForTest(gameWithGarden);
    }

    TrueWithMessage(
        gameWithGarden.Events.Any(eventItem =>
            eventItem.Payload is CardUseFinishedEvent finished &&
            finished.ResolutionId == frame.Id &&
            finished.CardKind == CardKind.PeachGarden),
        "PeachGarden finished event");
    var recovered = gameWithGarden.State.Players.Single(player => player.Seat == injuredSeat);
    Equal(recovered.MaxHp, recovered.Hp);
    TrueWithMessage(
        gameWithGarden.Events.Any(eventItem =>
            eventItem.Payload is RecoveryAppliedEvent recovery &&
            recovery.SourceSeat == 0 &&
            recovery.TargetSeat == injuredSeat &&
            recovery.Amount == 1 &&
            recovery.RemainingHp == recovered.MaxHp),
        "PeachGarden recovery event");
    True(!gameWithGarden.Events.Any(eventItem =>
        eventItem.Payload is DamageRequestedEvent damage &&
        damage.SourceCard == CardKind.PeachGarden));
    True(gameWithGarden.CardMovements.Any(movement =>
        movement.CardId == frame.CardId &&
        movement.From == CardLocation.Hand(0) &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.Use));
    True(gameWithGarden.CardMovements.Any(movement =>
        movement.CardId == frame.CardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.UseFinished));
    Equal(0, gameWithGarden.ResolutionStack.Count);
    Equal(
        CardLocation.DiscardPile,
        gameWithGarden.CreateCardZoneDiagnostics()
            .Single(card => card.CardId == frame.CardId)
            .Location);
    AssertCardInventory(gameWithGarden);
}

static void FiveGrainsFlow()
{
    GameEngine? selectedGame = null;
    CardUseFrame? draftFrame = null;
    EngineRunResult? afterUse = null;
    for (var seed = 1; seed <= 512 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 180
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        var action = game.GetHumanLegalActions()
            .FirstOrDefault(candidate => candidate.Kind == LegalActionKind.FiveGrains);
        if (result.Status != EngineStatus.AwaitingHumanPlay || action is null)
        {
            continue;
        }

        result = game.DriveHumanPlay(action.CardId!.Value, null, advanceToHumanBoundary: false);
        result = ResolveNullificationWindowForTest(game, result);
        var candidateFrame = game.ResolutionStack.OfType<CardUseFrame>()
            .SingleOrDefault(candidate => candidate.CardKind == CardKind.FiveGrains);
        if (result.Status == EngineStatus.AwaitingHumanCardSelection &&
            candidateFrame is not null &&
            candidateFrame.TargetSeats.Count == 8 &&
            candidateFrame.TargetIndex == 0 &&
            result.State.PublicRevealedCards.Count == 8)
        {
            selectedGame = game;
            draftFrame = candidateFrame;
            afterUse = result;
        }
    }

    if (selectedGame is null || draftFrame is null || afterUse is null)
    {
        throw new InvalidOperationException("No deterministic FiveGrains public draft boundary was found.");
    }

    var gameWithDraft = selectedGame!;
    var frame = draftFrame!;
    var startedState = afterUse!.State;
    var prompt = gameWithDraft.PendingDecision!;
    Equal(DecisionKind.SelectHarvestCard, prompt.Kind);
    Equal(EngineStatus.AwaitingHumanCardSelection, startedState.Status);
    Equal(0, frame.TargetIndex);
    Equal(9, startedState.ProcessingCardCount);
    Equal(8, startedState.PublicRevealedCards.Count);
    Equal(8, prompt.ValidCardIds.Count);
    True(prompt.ValidCardIds.OrderBy(id => id)
        .SequenceEqual(startedState.PublicRevealedCards.Select(card => card.Id).OrderBy(id => id)));
    Equal(prompt.ValidCardIds.Count, prompt.Choices.Count);
    True(prompt.Choices.All(choice =>
        choice.Parameters.GetValueOrDefault("action") == "harvest-pick" &&
        choice.Cards.Count == 1 &&
        prompt.ValidCardIds.Contains(choice.Cards[0])));

    var otherViewer = gameWithDraft.CreateSnapshot(1);
    Equal<PendingDecision?>(null, otherViewer.PendingDecision);
    Equal(8, otherViewer.PublicRevealedCards.Count);
    True(otherViewer.Players.Single(player => player.Seat == 0).Hand.Count == 0);
    True(startedState.Players.Single(player => player.Seat == 0).Hand
        .Where(card => !prompt.ValidCardIds.Contains(card.Id))
        .All(card => otherViewer.Players.Single(player => player.Seat == 0).Hand.All(hidden => hidden.Id != card.Id)));
    True(gameWithDraft.SerializeState().Contains("PublicRevealedCards", StringComparison.Ordinal));
    True(!gameWithDraft.SerializeState().Contains("ResolutionStack", StringComparison.Ordinal));
    True(gameWithDraft.ResolutionStack[^1] is CardUseFrame cardUse &&
         cardUse.CardKind == CardKind.FiveGrains &&
         cardUse.TargetIndex == 0);
    True(gameWithDraft.Events.Any(eventItem =>
        eventItem.Payload is CardsRevealedEvent revealed &&
        revealed.ResolutionId == frame.Id &&
        revealed.Cards.Count == 8 &&
        revealed.Cards.Select(card => card.Id).SequenceEqual(startedState.PublicRevealedCards.Select(card => card.Id))));
    True(gameWithDraft.CardMovements.Any(movement =>
        movement.From == CardLocation.DrawPile &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.Reveal));

    var beforeInvalid = gameWithDraft.SerializeState();
    var invalid = gameWithDraft.Submit(new AnswerPromptCommand(
        0,
        prompt.PromptId,
        new ChoiceId("harvest.card-fake"),
        gameWithDraft.Revision));
    False(invalid.Accepted);
    Equal(CommandErrorCode.InvalidChoice, invalid.Error!.Code);
    Equal(beforeInvalid, gameWithDraft.SerializeState());

    var selectedCardId = prompt.Choices[0].Cards.Single();
    var afterHumanPick = gameWithDraft.DriveHumanSelectHarvestCard(
        selectedCardId,
        advanceToHumanBoundary: false);
    Equal(EngineStatus.Running, afterHumanPick.Status);
    Equal<PendingDecision?>(null, afterHumanPick.State.PendingDecision);
    Equal(7, afterHumanPick.State.PublicRevealedCards.Count);
    Equal(8, afterHumanPick.State.ProcessingCardCount);
    Equal(1, afterHumanPick.State.Players.Single(player => player.Seat == 0).Hand.Count(card => card.Id == selectedCardId));
    Equal(DecisionKind.SelectHarvestCard, gameWithDraft.CreateSnapshot(1).PendingDecision!.Kind);
    Equal<PendingDecision?>(null, gameWithDraft.CreateSnapshot(2).PendingDecision);

    var guard = 0;
    while (gameWithDraft.ResolutionStack.OfType<CardUseFrame>()
               .Any(cardUse => cardUse.Id == frame.Id) &&
           guard++ < 32)
    {
        True(gameWithDraft.State.Status == EngineStatus.Running);
        gameWithDraft.DriveAdvanceOneStep();
    }

    TrueWithMessage(guard < 32, "FiveGrains draft completes within one step per picker");
    TrueWithMessage(gameWithDraft.Events.Any(eventItem =>
        eventItem.Payload is CardUseFinishedEvent finished &&
        finished.ResolutionId == frame.Id &&
        finished.CardKind == CardKind.FiveGrains), "FiveGrains finished event");
    var selections = gameWithDraft.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<HarvestCardSelectedEvent>()
        .Where(selection => selection.ResolutionId == frame.Id)
        .ToArray();
    Equal(frame.TargetSeats.Count, selections.Length);
    True(selections.Select(selection => selection.PlayerSeat).SequenceEqual(frame.TargetSeats));
    True(selections.All(selection =>
        gameWithDraft.CreateCardZoneDiagnostics()
            .Single(card => card.CardId == selection.CardId)
            .Location == CardLocation.Hand(selection.PlayerSeat)));
    True(gameWithDraft.CardMovements.Any(movement =>
        movement.CardId == selectedCardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.Hand(0) &&
        movement.Reason == CardMoveReasons.HarvestPick));
    True(gameWithDraft.CardMovements.Any(movement =>
        movement.CardId == frame.CardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.UseFinished));
    Equal(0, gameWithDraft.State.PublicRevealedCards.Count);
    Equal(0, gameWithDraft.State.ProcessingCardCount);
    Equal(0, gameWithDraft.ResolutionStack.Count);
    AssertCardInventory(gameWithDraft);
}

static void FireAttackFlow()
{
    GameEngine? selectedGame = null;
    LegalAction? selectedAction = null;
    PendingDecision? revealPrompt = null;
    PendingDecision? discardPrompt = null;
    CardUseFrame? selectedFrame = null;
    for (var seed = 1; seed <= 8_192 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 180
        }, StandardContentRegistry.Create());
        var result = game.DriveStart();
        if (HasSkill(game, "standard:yuanhu"))
        {
            continue;
        }

        if (result.Status != EngineStatus.AwaitingHumanPlay)
        {
            continue;
        }

        var action = game.GetHumanLegalActions()
            .FirstOrDefault(candidate =>
                candidate.Kind == LegalActionKind.FireAttack &&
                candidate.TargetSeat is not null and not 0);
        if (action is null)
        {
            continue;
        }

        var targetSeat = action.TargetSeat!.Value;
        var targetSkills = game.CreateSnapshot(0, revealAll: true).Players
            .Single(player => player.Seat == targetSeat).Skills;
        if (targetSkills?.Any(skill => skill.ContentId is "standard:yiji" or "standard:jieming" or "standard:yuanhu") == true)
        {
            continue;
        }

        result = game.DriveHumanPlay(action.CardId!.Value, targetSeat, advanceToHumanBoundary: false);
        if (result.Status != EngineStatus.Running || game.PendingDecision is not null)
        {
            continue;
        }

        var targetView = game.CreateSnapshot(targetSeat);
        var candidateRevealPrompt = targetView.PendingDecision;
        if (candidateRevealPrompt is not { Kind: DecisionKind.FireAttackReveal } ||
            candidateRevealPrompt.ValidCardIds.Count == 0)
        {
            continue;
        }

        var sourceViewBeforeReveal = game.CreateSnapshot(0);
        Equal<PendingDecision?>(null, sourceViewBeforeReveal.PendingDecision);
        foreach (var cardId in candidateRevealPrompt.ValidCardIds)
        {
            False(SnapshotJson.Serialize(sourceViewBeforeReveal).Contains(
                $"\"Id\": {cardId},",
                StringComparison.Ordinal));
        }

        var candidateFrame = game.ResolutionStack.OfType<CardUseFrame>()
            .SingleOrDefault(frame => frame.CardKind == CardKind.FireAttack);
        if (candidateFrame is null)
        {
            continue;
        }

        result = game.DriveAdvanceOneStep();
        var candidateDiscardPrompt = game.PendingDecision;
        if (result.Status != EngineStatus.AwaitingHumanCardSelection ||
            candidateDiscardPrompt is not { Kind: DecisionKind.FireAttackDiscard, PlayerSeat: 0 } ||
            !candidateDiscardPrompt.Choices.Any(choice =>
                choice.Parameters.GetValueOrDefault("response") == "fire-attack-discard"))
        {
            continue;
        }

        if (game.State.PublicRevealedCards.Count != 1 ||
            game.State.ProcessingCardCount != 1)
        {
            continue;
        }

        selectedGame = game;
        selectedAction = action;
        revealPrompt = candidateRevealPrompt;
        discardPrompt = candidateDiscardPrompt;
        selectedFrame = candidateFrame;
    }

    if (selectedGame is null || selectedAction is null || revealPrompt is null ||
        discardPrompt is null || selectedFrame is null)
    {
        throw new InvalidOperationException("No deterministic FireAttack damage boundary was found.");
    }

    var gameWithFireAttack = selectedGame!;
    var actionToUse = selectedAction!;
    var frame = selectedFrame!;
    var targetSeatAtBoundary = actionToUse.TargetSeat!.Value;
    var revealedEvent = gameWithFireAttack.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<FireAttackCardRevealedEvent>()
        .Single(eventItem => eventItem.ResolutionId == frame.Id);
    var discardChoice = discardPrompt.Choices.First(choice =>
        choice.Parameters.GetValueOrDefault("response") == "fire-attack-discard");
    var matchingDiscardCardId = discardChoice.Cards.Single();
    var sourceBefore = gameWithFireAttack.CreateSnapshot(0, revealAll: true)
        .Players.Single(player => player.Seat == 0);
    var targetBefore = gameWithFireAttack.CreateSnapshot(0, revealAll: true)
        .Players.Single(player => player.Seat == targetSeatAtBoundary);
    var ordinaryViewer = gameWithFireAttack.CreateSnapshot(1);
    TrueWithMessage(ordinaryViewer.PublicRevealedCards.Count == 1, "FireAttack publishes the revealed card");
    TrueWithMessage(targetBefore.Hand.Any(card => card.Id == revealedEvent.CardId),
        "formal FireAttack keeps the revealed card in the target hand");
    TrueWithMessage(
        ordinaryViewer.Players.SelectMany(player => player.Hand).All(card => card.Id != matchingDiscardCardId),
        "source discard remains private in an ordinary viewer");

    var invalid = gameWithFireAttack.Submit(new AnswerPromptCommand(
        0,
        discardPrompt.PromptId,
        new ChoiceId("fire-attack.fake"),
        gameWithFireAttack.Revision));
    False(invalid.Accepted);
    Equal(CommandErrorCode.InvalidChoice, invalid.Error!.Code);

    var accepted = gameWithFireAttack.Submit(new AnswerPromptCommand(
        0,
        discardPrompt.PromptId,
        discardChoice.Id,
        gameWithFireAttack.Revision));
    TrueWithMessage(accepted.Accepted, "FireAttack discard choice accepted");
    accepted = gameWithFireAttack.Submit(new AdvanceCommand(gameWithFireAttack.Revision));
    TrueWithMessage(accepted.Accepted, "FireAttack discard continuation accepted");
    Equal(EngineStatus.AwaitingHumanPlay, accepted.State.Status);
    Equal(0, accepted.State.ProcessingCardCount);
    Equal(0, gameWithFireAttack.ResolutionStack.Count);
    Equal(0, accepted.State.PublicRevealedCards.Count);

    var resolved = gameWithFireAttack.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<FireAttackResolvedEvent>()
        .Single(eventItem => eventItem.ResolutionId == frame.Id);
    Equal(revealedEvent.CardId, resolved.RevealedCardId);
    Equal(revealedEvent.Suit, resolved.RevealedSuit);
    Equal(matchingDiscardCardId, resolved.MatchingDiscardCardId);
    True(resolved.CausedDamage);
    TrueWithMessage(gameWithFireAttack.Events.Any(eventItem =>
        eventItem.Payload is DamageRequestedEvent damage &&
        damage.SourceSeat == 0 &&
        damage.TargetSeat == targetSeatAtBoundary &&
        damage.Amount == 1 &&
        damage.SourceCard == CardKind.FireAttack &&
        damage.Nature == DamageNature.Fire), "FireAttack emits typed fire damage");
    var targetAfter = gameWithFireAttack.CreateSnapshot(0, revealAll: true)
        .Players.Single(player => player.Seat == targetSeatAtBoundary);
    Equal(targetBefore.Hp - 1, targetAfter.Hp);
    Equal(targetBefore.HandCount, targetAfter.HandCount);
    TrueWithMessage(targetAfter.Hand.Any(card => card.Id == revealedEvent.CardId),
        "formal FireAttack reveal remains in hand after damage");
    var sourceAfter = gameWithFireAttack.CreateSnapshot(0, revealAll: true)
        .Players.Single(player => player.Seat == 0);
    TrueWithMessage(
        sourceBefore.HandCount - 1 == sourceAfter.HandCount,
        $"FireAttack source hand expected {sourceBefore.HandCount - 1}, actual {sourceAfter.HandCount}, " +
        $"discard card {matchingDiscardCardId} location " +
        $"{gameWithFireAttack.CreateCardZoneDiagnostics().Single(card => card.CardId == matchingDiscardCardId).Location}");

    TrueWithMessage(gameWithFireAttack.CardMovements.Any(movement =>
        movement.CardId == actionToUse.CardId &&
        movement.From == CardLocation.Hand(0) &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.Use), "FireAttack effect enters Processing");
    False(gameWithFireAttack.CardMovements.Any(movement =>
        movement.CardId == revealedEvent.CardId &&
        movement.From == CardLocation.Hand(targetSeatAtBoundary) &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.FireAttackReveal));
    TrueWithMessage(gameWithFireAttack.CardMovements.Any(movement =>
        movement.CardId == matchingDiscardCardId &&
        movement.From == CardLocation.Hand(0) &&
        movement.To == CardLocation.Processing &&
        movement.Reason == CardMoveReasons.FireAttackDiscard), "FireAttack same-suit discard movement");
    False(gameWithFireAttack.CardMovements.Any(movement =>
        movement.CardId == revealedEvent.CardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.FireAttackFinished));
    TrueWithMessage(gameWithFireAttack.CardMovements.Any(movement =>
        movement.CardId == matchingDiscardCardId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.FireAttackDiscardFinished), "FireAttack source discard finishes");
    TrueWithMessage(gameWithFireAttack.Events.Any(eventItem =>
        eventItem.Payload is CardUseFinishedEvent finished &&
        finished.ResolutionId == frame.Id &&
        finished.CardKind == CardKind.FireAttack), "FireAttack finished event");
    TrueWithMessage(gameWithFireAttack.AiThoughts.Any(thought =>
        thought.Candidates.Any(candidate =>
            candidate.Action.Kind == LegalActionKind.FireAttackReveal &&
            candidate.Reason.Contains("自己的私有手牌", StringComparison.Ordinal))),
        "FireAttack reveal AI uses its private snapshot");
    AssertCardInventory(gameWithFireAttack);
}

static void DyingResponseFlow()
{
    GameEngine? selectedGame = null;
    PendingDecision? dyingPrompt = null;
    EngineRunResult result = null!;
    for (var seed = 1; seed <= 512 && selectedGame is null; seed++)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            AdvanceAfterHumanCommands = false,
            UseInteractiveDiscard = false,
            Seed = seed,
            HumanSeat = 0,
            HumanRole = Role.Lord,
            MaxTurns = 180
        }, StandardContentRegistry.Create());
        result = game.DriveStart();
        var steps = 0;
        while (result.Status != EngineStatus.Completed && steps++ < 2_000)
        {
            if (result.Status == EngineStatus.AwaitingHumanDying)
            {
                var prompt = game.PendingDecision;
                if (prompt is { Choices.Count: > 1 } &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("response") == "peach"))
                {
                    selectedGame = game;
                    dyingPrompt = prompt;
                    break;
                }
            }

            result = result.Status switch
            {
                EngineStatus.AwaitingHumanPlay => game.DriveHumanEndPlay(advanceToHumanBoundary: false),
                EngineStatus.AwaitingHumanResponse => game.PendingDecision?.Kind == DecisionKind.RespondSlash
                    ? game.DriveHumanRespondSlash(useSlash: false, advanceToHumanBoundary: false)
                    : game.DriveHumanRespond(useDodge: false, advanceToHumanBoundary: false),
                EngineStatus.AwaitingHumanDying => game.DriveHumanRespondDying(usePeach: false, advanceToHumanBoundary: false),
                EngineStatus.AwaitingHumanCardSelection => ResolveFirstHarvestChoice(game),
                _ => game.DriveAdvanceOneStep()
            };
        }
    }

    if (selectedGame is null || dyingPrompt is null)
    {
        throw new InvalidOperationException("No human dying prompt with a Peach was found in the deterministic seed search.");
    }
    var gameWithDying = selectedGame!;
    var promptAtBoundary = dyingPrompt!;
    Equal(EngineStatus.AwaitingHumanDying, gameWithDying.State.Status);
    Equal(DecisionKind.RescueDying, promptAtBoundary.Kind);
    Equal(promptAtBoundary.TargetSeat, promptAtBoundary.SourceSeat);
    TrueWithMessage(promptAtBoundary.Choices.Any(choice => choice.Parameters["response"] == "peach"), "peach choice");
    TrueWithMessage(gameWithDying.ResolutionStack[^1] is DyingFrame dyingFrame &&
         gameWithDying.ResolutionStack[^2] is DamageFrame damageFrame &&
         dyingFrame.ParentFrameId == damageFrame.Id, "dying stack");
    var serializedDyingStack = JsonSerializer.Serialize(gameWithDying.ResolutionStack);
    TrueWithMessage(serializedDyingStack.Contains("dying", StringComparison.Ordinal), "dying stack serialization");

    var otherViewer = gameWithDying.CreateSnapshot(1);
    Equal<PendingDecision?>(null, otherViewer.PendingDecision);
    var hiddenPeachId = promptAtBoundary.Choices
        .First(choice => choice.Parameters["response"] == "peach")
        .Cards.Single();
    TrueWithMessage(otherViewer.Players.All(player => player.Hand.All(card => card.Id != hiddenPeachId)), "other viewer hides peach");

    var beforeInvalidChoice = gameWithDying.SerializeState();
    var invalidChoice = gameWithDying.Submit(new AnswerPromptCommand(
        gameWithDying.State.HumanSeat,
        promptAtBoundary.PromptId,
        new ChoiceId("dying.fake"),
        gameWithDying.Revision));
    TrueWithMessage(!invalidChoice.Accepted, "invalid dying choice rejected");
    Equal(CommandErrorCode.InvalidChoice, invalidChoice.Error!.Code);
    Equal(beforeInvalidChoice, gameWithDying.SerializeState());

    var originalRevision = gameWithDying.Revision;
    var peachChoice = promptAtBoundary.Choices
        .First(choice => choice.Parameters["response"] == "peach");
    var rescued = gameWithDying.Submit(new AnswerPromptCommand(
        gameWithDying.State.HumanSeat,
        promptAtBoundary.PromptId,
        peachChoice.Id,
        originalRevision));
    TrueWithMessage(rescued.Accepted, "peach command accepted");
    TrueWithMessage(gameWithDying.Events.Any(eventItem =>
        eventItem.Payload is DyingResponseEvent response &&
        response.UsedPeach && response.PeachCardId == hiddenPeachId), "dying peach event");
    TrueWithMessage(gameWithDying.Events.Any(eventItem =>
        eventItem.Payload is DyingResolvedEvent resolved && resolved.Survived), "dying survived event");
    TrueWithMessage(gameWithDying.ResolutionStack.All(frame =>
        frame is not DyingFrame dying || dying.VictimSeat != promptAtBoundary.TargetSeat),
        "completed dying frame removed");
    TrueWithMessage(gameWithDying.CardMovements.Any(movement =>
        movement.CardId == hiddenPeachId &&
        movement.From == CardLocation.Processing &&
        movement.To == CardLocation.DiscardPile &&
        movement.Reason == CardMoveReasons.UseFinished),
        "rescue Peach discarded through the recovery resolution");
    var recovery = gameWithDying.Events
        .Select(eventItem => eventItem.Payload)
        .OfType<RecoveryAppliedEvent>()
        .LastOrDefault(eventItem =>
            eventItem.TargetSeat == promptAtBoundary.TargetSeat &&
            eventItem.Amount == 1);
    NotNull(recovery);
    TrueWithMessage(recovery!.RemainingHp > 0,
        $"dying Peach recovery applied at hp={recovery.RemainingHp}");
}

static void ObserverFailuresAreIsolated()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        AdvanceAfterHumanCommands = false,
        UseInteractiveDiscard = false,
        Seed = 337,
        HumanSeat = 0,
        HumanRole = Role.Lord,
        MaxTurns = 100
    }, StandardContentRegistry.Create());
    var deliveredLogs = 0;
    var deliveredThoughts = 0;
    var deliveredStates = 0;
    var deliveredMovements = 0;

    game.LogAdded += _ => throw new InvalidOperationException("log observer failed");
    game.LogAdded += _ => deliveredLogs++;
    game.AiThoughtAdded += _ => throw new InvalidOperationException("thought observer failed");
    game.AiThoughtAdded += _ => deliveredThoughts++;
    game.StateChanged += _ => throw new InvalidOperationException("state observer failed");
    game.StateChanged += _ => deliveredStates++;
    game.CardMoved += _ => throw new InvalidOperationException("movement observer failed");
    game.CardMoved += _ => deliveredMovements++;

    var result = game.DriveStart();
    Equal(EngineStatus.AwaitingHumanPlay, result.Status);
    True(deliveredLogs > 0);
    True(deliveredStates > 0);
    True(deliveredMovements > 0);

    result = game.DriveHumanEndPlay(advanceToHumanBoundary: false);
    for (var step = 0; step < 8 && deliveredThoughts == 0; step++)
    {
        result = game.DriveAdvanceOneStep();
    }

    True(deliveredThoughts > 0);
    True(game.ObserverFailures.Any(failure => failure.NotificationType == nameof(game.LogAdded)));
    True(game.ObserverFailures.Any(failure => failure.NotificationType == nameof(game.AiThoughtAdded)));
    True(game.ObserverFailures.Any(failure => failure.NotificationType == nameof(game.StateChanged)));
    True(game.ObserverFailures.Any(failure => failure.NotificationType == nameof(game.CardMoved)));
    AssertCardInventory(game);
    True(result.Status != EngineStatus.NotStarted);
}

static void ReentrantAdvanceIsRejected()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        UseInteractiveDiscard = false,
        Seed = 71,
        HumanSeat = 0,
        HumanRole = Role.Lord
    }, StandardContentRegistry.Create());
    var rejected = false;
    game.LogAdded += entry =>
    {
        if (entry.Type != "CardsDrawn")
        {
            return;
        }

        rejected = game.Submit(new AdvanceCommand(game.Revision)).Error?.Code ==
            CommandErrorCode.ReentrantOperation;
    };

    var result = game.DriveStart();
    True(rejected);
    Equal(EngineStatus.AwaitingHumanPlay, result.Status);
    Equal(Winner.None, result.Winner);
    Equal(TurnPhase.Play, result.State.Phase);
}

static void UnknownPhaseFailsFast()
{
    var game = GameEngine.CreateStandard(new GameOptions
    {
        AdvanceAfterHumanCommands = false,
        UseInteractiveDiscard = false,
        Seed = 79,
        HumanSeat = 0,
        HumanRole = Role.Lord
    }, StandardContentRegistry.Create());
    game.DriveStart();
    game.DriveHumanEndPlay(advanceToHumanBoundary: false);

    var phaseField = global::FixtureRuntimeAccess.Engine.GetField("_phase", BindingFlags.Instance | BindingFlags.NonPublic);
    NotNull(phaseField);
    phaseField!.SetValue(game, (TurnPhase)999);

    Throws<InvalidOperationException>(() => game.DriveAdvanceOneStep());
}

static void SnapshotSerialization()
{
    var game = GameEngine.CreateStandard(new GameOptions { UseInteractiveDiscard = false, Seed = 123 }, StandardContentRegistry.Create());
    using var json = JsonDocument.Parse(game.SerializeState());
    Equal("Lord", json.RootElement.GetProperty("Players")[0].GetProperty("Role").GetString());
    Equal(8, json.RootElement.GetProperty("Players").GetArrayLength());
}

static bool HasSkill(GameEngine game, string skill) =>
    game.CreateSnapshot(0, revealAll: true).Players.Any(player => player.Skills?.Any(entry => entry.ContentId == skill) == true);

static void AssertCardInventory(GameEngine game)
{
    var cards = game.CreateCardZoneDiagnostics();
    Equal(cards.Count, cards.Select(card => card.CardId).Distinct().Count());

    var snapshot = game.CreateSnapshot(0, revealAll: true);
    Equal(snapshot.DrawPileCount, cards.Count(card => card.Location == CardLocation.DrawPile));
    Equal(snapshot.DiscardPileCount, cards.Count(card => card.Location == CardLocation.DiscardPile));
    Equal(snapshot.ProcessingCardCount, cards.Count(card => card.Location == CardLocation.Processing));
    foreach (var player in snapshot.Players)
    {
        var handCards = cards
            .Where(card => card.Location == CardLocation.Hand(player.Seat))
            .Select(card => card.CardId)
            .OrderBy(id => id)
            .ToArray();
        var snapshotCards = player.Hand.Select(card => card.Id).OrderBy(id => id).ToArray();
        Equal(player.HandCount, handCards.Length);
        TrueWithMessage(
            handCards.SequenceEqual(snapshotCards),
            $"hand snapshot mismatch for seat {player.Seat}: zone=[{string.Join(',', handCards)}], snapshot=[{string.Join(',', snapshotCards)}]");

        var equipmentCards = cards
            .Where(card => card.Location == CardLocation.Equipment(player.Seat))
            .OrderBy(card => card.CardId)
            .ToArray();
        var snapshotEquipment = player.Equipment
            .OrderBy(card => card.Id)
            .ToArray();
        Equal(equipmentCards.Length, player.Equipment.Count);
        TrueWithMessage(
            equipmentCards.Select(card => card.CardId).SequenceEqual(snapshotEquipment.Select(card => card.Id)),
            $"equipment snapshot mismatch for seat {player.Seat}: zone=[{string.Join(',', equipmentCards.Select(card => card.CardId))}], snapshot=[{string.Join(',', snapshotEquipment.Select(card => card.Id))}]");
        TrueWithMessage(
            equipmentCards.All(card => EquipmentCatalog.IsEquipment(card.CardKind)),
            $"non-equipment card in equipment zone for seat {player.Seat}");
        TrueWithMessage(
            equipmentCards.Select(card => EquipmentCatalog.Get(card.CardKind).Slot).Distinct().Count() == equipmentCards.Length,
            $"duplicate equipment slot for seat {player.Seat}");

        var judgmentCards = cards
            .Where(card => card.Location == CardLocation.Judgment(player.Seat))
            .OrderBy(card => card.CardId)
            .ToArray();
        var snapshotJudgment = player.Judgment
            .OrderBy(card => card.Id)
            .ToArray();
        Equal(judgmentCards.Length, snapshotJudgment.Length);
        TrueWithMessage(
            judgmentCards.Select(card => card.CardId).SequenceEqual(snapshotJudgment.Select(card => card.Id)),
            $"judgment snapshot mismatch for seat {player.Seat}: zone=[{string.Join(',', judgmentCards.Select(card => card.CardId))}], snapshot=[{string.Join(',', snapshotJudgment.Select(card => card.Id))}]");
        TrueWithMessage(
            judgmentCards.All(card =>
                card.CardKind is CardKind.Indulgence or CardKind.SupplyShortage or CardKind.Lightning ||
                game.ResolutionStack.OfType<JudgmentFrame>()
                    .Any(frame => frame.CardId == card.CardId)),
            $"unexpected card in judgment zone for seat {player.Seat}");
    }

    if (snapshot.Status == EngineStatus.Completed)
    {
        Equal(0, snapshot.ProcessingCardCount);
    }
}

static EngineRunResult ResolveFirstHarvestChoice(GameEngine game)
{
    var prompt = game.PendingDecision ??
        throw new InvalidOperationException("The test expected a human FiveGrains prompt.");
    var choice = prompt.Choices.FirstOrDefault() ??
        throw new InvalidOperationException("The test expected at least one FiveGrains choice.");
    return prompt.Kind switch
    {
        DecisionKind.SelectTargetCard => game.DriveHumanSelectTargetCardSlot(
            int.Parse(choice.Parameters["slot-index"], System.Globalization.CultureInfo.InvariantCulture),
            advanceToHumanBoundary: false),
        DecisionKind.FireAttackReveal or DecisionKind.FireAttackDiscard => game.DriveHumanSelectFireAttackCard(
            choice.Cards.Single(),
            advanceToHumanBoundary: false),
        _ => game.DriveHumanSelectHarvestCard(choice.Cards.Single(), advanceToHumanBoundary: false)
    };
}

static EngineRunResult ResolveIncidentalProgramTrigger(GameEngine game)
{
    var prompt = game.PendingDecision ??
        throw new InvalidOperationException("The test expected a published skill trigger.");
    Equal(DecisionKind.ProgramTrigger, prompt.Kind);
    var choice = prompt.Choices.FirstOrDefault(candidate =>
            candidate.Parameters.GetValueOrDefault("program-action") == "skip") ??
        prompt.Choices.FirstOrDefault(candidate =>
            candidate.Parameters.GetValueOrDefault("program-action") == "activate") ??
        prompt.Choices.FirstOrDefault() ??
        throw new InvalidOperationException("The published skill trigger has no executable choice.");
    var answer = game.Submit(new AnswerPromptCommand(
        prompt.PlayerSeat, prompt.PromptId, choice.Id, game.Revision));
    TrueWithMessage(answer.Accepted, "published skill trigger choice accepted");
    return answer.Result;
}

static EngineRunResult DrivePublishedPlayAction(GameEngine game, LegalAction action)
{
    var prompt = game.PendingDecision ??
        throw new InvalidOperationException("The test expected a published play prompt.");
    var accepted = game.Submit(new PlayCardCommand(
        prompt.PlayerSeat, action.CardId!.Value, action.TargetSeats,
        game.Revision, prompt.PromptId, action.PlayedCardKind, action.TargetCardId)
    {
        ConversionSource = action.ConversionSource,
        AdditionalConversionSources = action.AdditionalConversionSources,
    });
    TrueWithMessage(accepted.Accepted, "published exact play action accepted");
    return accepted.Result;
}

static EngineRunResult ResolveNullificationWindowForTest(
    GameEngine game,
    EngineRunResult? initial = null)
{
    var result = initial ?? new EngineRunResult(
        game.State.Status,
        game.State.Winner,
        game.State,
        game.PendingDecision,
        game.Revision);
    for (var step = 0;
         step < 256 && game.ResolutionStack.Any(frame =>
             frame is NullificationWindowFrame or TargetCardSelectionFrame);
         step++)
    {
        result = game.PendingDecision?.Kind switch
        {
            DecisionKind.Nullification => game.DriveHumanRespondNullification(
                useNullification: false,
                advanceToHumanBoundary: false),
            DecisionKind.SelectTargetCard => game.DriveHumanSelectTargetCardSlot(
                int.Parse(
                    game.PendingDecision.Choices.First().Parameters["slot-index"],
                    System.Globalization.CultureInfo.InvariantCulture),
                advanceToHumanBoundary: false),
            _ => game.DriveAdvanceOneStep()
        };
    }

    if (game.ResolutionStack.Any(frame =>
            frame is NullificationWindowFrame or TargetCardSelectionFrame))
    {
        throw new InvalidOperationException("The test Nullification window did not settle.");
    }

    return result;
}

static void AssertPublishedCardTotal(GameSnapshot snapshot)
{
    Equal(
        90,
        snapshot.DrawPileCount +
        snapshot.DiscardPileCount +
        snapshot.ProcessingCardCount +
        snapshot.Players.Sum(player =>
            player.HandCount + player.Equipment.Count + player.Judgment.Count));
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}

static void True(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Expected condition to be true.");
    }
}

static void TrueWithMessage(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException($"Expected condition to be true: {message}.");
    }
}

static void False(bool condition)
{
    if (condition)
    {
        throw new InvalidOperationException("Expected condition to be false.");
    }
}

static void NotNull(object? value)
{
    if (value is null)
    {
        throw new InvalidOperationException("Expected a non-null value.");
    }
}

static void Throws<TException>(Action action)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name} to be thrown.");
}

static void ThrowsFor<TException>(Action action, string expectation)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException(
        $"Expected {typeof(TException).Name} to be thrown for {expectation}.");
}

sealed class SyntheticPackage : IGameContentPackage
{
    private readonly Action<IContentRegistryBuilder> _register;

    public SyntheticPackage(
        string id,
        Action<IContentRegistryBuilder> register,
        params PackageDependency[] dependencies)
    {
        _register = register;
        Manifest = new PackageManifest(id, new Version(1, 0, 0), dependencies);
    }

    public PackageManifest Manifest { get; }

    public void Register(IContentRegistryBuilder builder) => _register(builder);
}


sealed class ModifiedStandardContentPackage : IGameContentPackage
{
    private readonly StandardContentPackage _inner = new();

    public PackageManifest Manifest => _inner.Manifest;

    public void Register(IContentRegistryBuilder builder) =>
        _inner.Register(new ModifiedStandardContentBuilder(builder));
}


sealed class ModifiedStandardContentBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
{
    public void AddModeFeatureFactory(IGameModeFeatureFactory factory) => inner.AddModeFeatureFactory(factory);
    public bool HasModeFeatureFactory(string id) => inner.HasModeFeatureFactory(id);
    public void AddEquipmentContent(EquipmentContentPackage package) => inner.AddEquipmentContent(package);

    public void AddCard(ContentCardDefinition definition) => inner.AddCard(
        definition.Id == "standard:slash"
            ? definition with { Description = $"{definition.Description}（同版本内容漂移）" }
            : definition);

    public void AddSkill(ContentSkillDefinition definition) => inner.AddSkill(definition);

    public void AddGeneral(ContentGeneralDefinition definition) => inner.AddGeneral(definition);

    public void AddDeck(ContentDeckRecipe definition) => inner.AddDeck(definition);

    public void AddMode(ContentModeDefinition definition) => inner.AddMode(definition);
}
