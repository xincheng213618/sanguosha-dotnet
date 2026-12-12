# 武将规则来源与版本核对

来源用于确定本项目采用的具体产品线与技能版本。当前是否实现由人物资料、技能规则、运行时注册和行为证明共同确定；页面收录数与抓取结果不是仓库完成度。

## 来源优先级

1. 以对应平台的 BWIKI 武将页和技能页为版本依据。记录所采用的栏目和页面修订，区分同名武将、历史版本和测试服记录。 [三国杀 BWIKI](https://wiki.biligame.com/sgs/%E9%A6%96%E9%A1%B5)
2. 用萌娘百科的跨平台武将目录查找缺漏和交叉核对。遇到同名技能差异时，记录各百科的版本栏目和待确认的裁定。 [萌娘百科跨平台武将导航](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%BC%A0%E8%8A%9D)
3. 技能标签、结算形态和术语可参照百科的规则说明。 [BWIKI 技能概念介绍](https://wiki.biligame.com/sgs/%E6%8A%80%E8%83%BD%E6%A6%82%E5%BF%B5%E4%BB%8B%E7%BB%8D)

离线参考数据及刷新命令见[参考数据](BWIKI_REFERENCE_DATA.md)。每个人物的来源 JSON、合同与工程默认保存于 `sources/`、`generals/` 和 `skill-composition/`。

## 记录内容

- 稳定人物和技能 ID、产品线、规则版本或页面日期、人物属性、技能顺序与结算摘要。
- 实际来源 URL、抓取状态、百科栏目、证据及需要的内容哈希。
- 百科之间的差别、采用的裁定和需要另行注明的工程解释。
- 头像/立绘来源、资源键和哈希；素材下载、绑定与规则行为分别核实。

同名技能的派生技能、随机池、选项顺序、期限和特殊牌区处理分别按所选版本核对。

## 已补的界、势版本

- [SP太史慈与界SP太史慈](sources/card-sp-taishi-ci.md)（天同）。群，4 体力。两版【击虚】共用私下猜测及统一公布流程。普通版要求猜测者体力相同，界版按自己体力限制人数，并按猜错人数增加本阶段出杀次数。
- [界SP黄月英](sources/card-jie-sp-huang-yueying.md)（天同）。群，3 体力。【机巧】按弃牌总数加其中装备牌数亮牌。【玲珑】按防具、坐骑、宝物的实际装备情况提供效果。
- [界蔡邕](sources/card-jie-cai-yong.md)（天机）。群，3 体力。【通博】换“书”后可以选出四张交给其他角色，四花色全部送达后回复体力并提高“书”的上限。
- [步骘·小程序](sources/card-mini-bu-zhi.md)（2026 年 7 月）。吴，3 体力。BWIKI 的界限技能栏与萌娘百科的小程序历史版对应，按明确署名的版本登记一次。【弘德】可选自己，【定叛】按存活人数计算，至多五次。
- [界张梁](sources/card-jie-zhang-liang.md)（一将成名）。群，4 体力。【集军】收取判定牌作“方”，【方统】移去的“方”合计超过 36 点时造成 3 点雷电伤害。
- [界杜畿](sources/card-jie-du-ji.md)（一将成名）。魏，3 体力。【安东】处理伤害来源的选择与空手后的代选，【应势】按本次受邀使用的【杀】结算奖励。
- [界诸葛瞻](sources/card-jie-zhuge-zhan.md)（雁翎耀光·雷寂）。蜀，3 体力。【罪论】准备阶段摸牌，结束阶段按未达成项放回手牌。【父荫】按手牌数防护，满体力时获得【火计】【看破】。
- 势娄圭（移动）。魏，3 体力。[测试版](sources/card-test-shi-lou-gui.md)与[精英测试 I](sources/card-elite-i-shi-lou-gui.md)共用现版【灌沙】【急御】的结算。按出牌阶段区分【急御】复原不限次数、一次和两次。测试服 2 版与精英测试 I 合并，精英测试 II 与现版合并。
- 界辛宪英（OL）。魏势力、3 体力，【才识】按轮内首次使用的牌类别增加手牌上限，达到全场最高可选人回复。【忠鉴】先展示对手手牌，同色和同名各自结算。[Card 规则说明](sources/card-ol-jie-xin-xianying.md) · [界辛宪英百科修订 33706](https://wiki.biligame.com/sgsol/index.php?title=界辛宪英&oldid=33706)
- 界曹节（OL）。群势力、3 体力，【守玺】弃置含伤害牌的手牌反击，原牌未伤及本人时补至手牌上限。【惠民】与所选角色各摸一张，并按所选人数提高上限至下回合开始。[Card 规则说明](sources/card-ol-jie-cao-jie.md) · [界曹节百科修订 34930](https://wiki.biligame.com/sgsol/index.php?title=界曹节&oldid=34930)
- 界钟会（OL）。Card 八人经典身份将池已收录本地界钟会，采用现版【权计】【自立】【排异】机制。原有移动界钟会有自己的选将条目。 [Card 规则说明](sources/card-jie-zhong-hui.md) · [界钟会百科修订 34876](https://wiki.biligame.com/sgsol/index.php?title=%E7%95%8C%E9%92%9F%E4%BC%9A&oldid=34876)
- 界钟会（一将成名）。魏势力、4 体力，【权计】可因实际受伤或被取得牌触发，【自立】同时回复和摸牌，【排异】的摸牌、伤害各有独立额度。 [Card 规则说明](sources/card-anniversary-jie-zhong-hui.md) · [界钟会百科修订 9147](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%92%9F%E4%BC%9A&oldid=9147)
- 界郭皇后（移动）。Card 八人经典身份将池收录独立的魏势力、3 体力的移动界郭皇后，采用百科修订 41000 的【矫诏】【殚心】。 [Card 规则说明](sources/card-mobile-jie-guo-huang-hou.md) · [移动界郭皇后百科](https://wiki.biligame.com/msgs/%E7%95%8C%E9%83%AD%E7%9A%87%E5%90%8E)
- 界郭皇后（一将成名）。魏势力、3 体力，先展示自己的牌并由最近的其他角色声明，【殚心】依次改写声明者、目标限制和类别额度。 [Card 规则说明](sources/card-anniversary-jie-guo-huang-hou.md) · [界郭皇后百科修订 36036](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%83%AD%E7%9A%87%E5%90%8E&oldid=36036)
- 界马谡（一将成名）。Card 八人经典身份将池收录蜀势力、3 体力的界马谡，采用百科的多目标【散谣】和【制蛮】。 [Card 规则说明](sources/card-jie-ma-su.md) · [界马谡百科修订 17182](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%A9%AC%E8%B0%A1&oldid=17182)
- 界朱然（OL）。Card 八人经典身份将池收录吴势力、4 体力的独立界朱然，采用萌娘百科收录的 2026 上线版【胆守】，含尾弃清空手牌后的委托。 [Card 规则说明](sources/card-ol-jie-zhu-ran.md) · [界朱然百科](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9C%B1%E7%84%B6#OL%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42026)
- 界朱桓（OL）。吴势力、4 体力，采用萌娘百科收录的 2026 上线版【奋励】与【平寇】。奋励按三项场上最大值分别确认资格，平寇的伤害结算后可摸两张并补行本回合跳过的一个阶段。 [Card 规则说明](sources/card-ol-jie-zhu-huan.md) · [界朱桓百科](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9C%B1%E6%A1%93#OL%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42026)
- 界荀攸（一将成名）。Card 八人经典身份将池收录魏势力、3 体力的独立界荀攸，采用 BWIKI 记载的【奇策】与【智愚】。 [Card 规则说明](sources/card-jie-xun-you.md) · [界荀攸百科](https://wiki.biligame.com/sgs/%E7%95%8C%E8%8D%80%E6%94%B8)
- 界诸葛诞（一将成名）。Card 八人经典身份将池收录魏势力、4 体力的独立界诸葛诞，采用其他角色首次进入濒死时发动的【功獒】、【举义】和摸两张牌的【威重】。 [Card 规则说明](sources/card-jie-zhuge-dan.md) · [界诸葛诞百科修订 54183](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E8%AF%B8%E8%91%9B%E8%AF%9E&oldid=54183)
- 界马忠（一将成名）。蜀势力、4 体力，采用弃一张牌、从弃牌堆随机获得【杀】并追踪该牌离手的【抚蛮】。 [Card 规则说明](sources/card-jie-ma-zhong.md) · [界马忠百科修订 39310](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%A9%AC%E5%BF%A0&oldid=39310)
- 界韩浩史涣（一将成名）。魏势力、4 体力，【慎断】以黑色非锦囊实体转化无距离限制的【兵粮寸断】，【勇略】采用六阶段入口与三传统区域。 [Card 规则说明](sources/card-jie-han-hao-shi-huan.md) · [界韩浩史涣百科修订 32231](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%9F%A9%E6%B5%A9%E5%8F%B2%E6%B6%A3&oldid=32231)
- 界公孙渊（一将成名）。群势力、4 体力，【怀异】展示单色手牌时摸一张并放宽本阶段发动上限，展示双色手牌时按实际弃牌数确定取牌上限。 [Card 规则说明](sources/card-jie-gongsun-yuan.md) · [BWIKI 界公孙渊](https://wiki.biligame.com/sgs/%E7%95%8C%E5%85%AC%E5%AD%99%E6%B8%8A)
- 界郭图逢纪（一将成名）。群势力、3 体力，采用出牌阶段结束时判定回复的【急攻】和先摸牌再确定弃牌目标的【饰非】。 [Card 规则说明](sources/card-jie-guo-tu-feng-ji.md) · [界郭图逢纪百科修订 32239](https://wiki.biligame.com/sgs/%E7%95%8C%E9%83%AD%E5%9B%BE%E9%80%A2%E7%BA%AA)
- 界马岱（一将成名）。蜀势力、4 体力，【潜袭】在本回合封同色手牌、无视目标的同色防具，并在目标每次实际回复体力后摸两张牌。 [Card 规则说明](sources/card-jie-ma-dai.md) · [界马岱百科修订 35327](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%A9%AC%E5%B2%B1&oldid=35327)
- 界马岱（移动海外服）。蜀势力、4 体力，【潜袭】先封同色手牌。本回合用【杀】伤到同一目标后，结束阶段追加另一种颜色的限制，持续至目标下回合结束。 [Card 规则说明](sources/card-overseas-jie-ma-dai.md) · [萌娘百科马岱](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%A9%AC%E5%B2%B1#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42022)
- 界曹冲（一将成名）。魏势力、3 体力，【称象】取牌点数恰为 13 时恢复正面并解除连环，【仁心】可防止其他 1 体力角色即将受到的伤害。 [Card 规则说明](sources/card-anniversary-jie-cao-chong.md) · [界曹冲百科修订 54960](https://wiki.biligame.com/sgs/%E7%95%8C%E6%9B%B9%E5%86%B2)
- 界郭淮（一将成名）。魏势力、4 体力，【精策】按本回合用牌数和花色数，在结束阶段结算后获得一个或两个额外阶段。 [Card 规则说明](sources/card-anniversary-jie-guo-huai.md) · [界郭淮百科修订 26819](https://wiki.biligame.com/sgs/%E7%95%8C%E9%83%AD%E6%B7%AE)
- 界文聘（一将成名）。魏势力、5 体力，【镇卫】可以保护体力相同的其他角色，文聘、受保护者和用牌者须为三名不同角色。 [Card 规则说明](sources/card-anniversary-jie-wen-pin.md) · [界文聘百科修订 51645](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E6%96%87%E8%81%98&oldid=51645)
- 界全琮（一将成名）。吴势力、4 体力，【邀名】拥有独立的三项回合额度，可弃他人手牌、令他人摸牌，或由任一角色弃牌后摸等量牌。 [Card 规则说明](sources/card-anniversary-jie-quan-cong.md) · [界全琮百科修订 32236](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E5%85%A8%E7%90%AE&oldid=32236)
- 界顾雍（一将成名）。吴势力、3 体力，【慎行】按本出牌阶段此前发动次数弃零至两张牌，【秉壹】展示同色手牌可令数名角色摸牌，同点数时顾雍再摸一张。 [Card 规则说明](sources/card-anniversary-jie-gu-yong.md) · [界顾雍百科修订 32232](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E9%A1%BE%E9%9B%8D&oldid=32232)
- 界曹彰（一将成名）。魏势力、4 体力，【将驰】在出牌阶段开始时可摸二并封【杀】、单独摸一，或弃牌获得该阶段的额外【杀】次数与距离效果。 [Card 规则说明](sources/card-anniversary-jie-cao-zhang.md) · [BWIKI·界曹彰](https://wiki.biligame.com/sgs/%E7%95%8C%E6%9B%B9%E5%BD%B0)
- 界吴国太（一将成名）。吴势力、3 体力，【甘露】先交换装备再判断是否弃手牌，【补益】弃掉最后一张手牌后让濒死角色摸一张。 [Card 规则说明](sources/card-anniversary-jie-wu-guo-tai.md) · [BWIKI·界吴国太修订 36463](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E5%90%B4%E5%9B%BD%E5%A4%AA&oldid=36463)
- 界周仓（一将成名）。蜀势力、4 体力，【忠勇】一并交出结算的【杀】和目标响应的【闪】，按实际受领牌的颜色分别结算摸牌和追加用【杀】。 [Card 规则说明](sources/card-anniversary-jie-zhou-cang.md) · [BWIKI·界周仓修订 32230](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E5%91%A8%E4%BB%93&oldid=32230)
- 界朱治（一将成名）。吴势力、4 体力，【安国】按全场最低的手牌数、体力值和装备区牌数分别结算，目标与朱治合计完成三项时，朱治可选牌重铸。[Card 规则说明](sources/card-anniversary-jie-zhu-zhi.md) · [BWIKI·界朱治修订 52861](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E6%9C%B1%E6%B2%BB&oldid=52861)
- 界王异（一将成名）。魏势力、4 体力，按项目指定规则，【贞烈】可获得用牌者的一张牌或在该回合结束阶段发动【秘计】。【秘计】按已损失体力摸牌，再交出至多等量自己的牌。 [Card 规则说明](sources/card-anniversary-jie-wang-yi.md)
- 界廖化（一将成名）。蜀势力、4 体力，【当先】在额外出牌阶段开始时失去体力并从弃牌堆获得【杀】。【伏枥】按势力数回复和补牌，并将这项【当先】效果改为可选。 [Card 规则说明](sources/card-anniversary-jie-liao-hua.md) · [BWIKI 界廖化修订 32215](https://wiki.biligame.com/sgs/%E7%95%8C%E5%BB%96%E5%8C%96)
- 界韩当（一将成名）。吴势力、4 体力，【弓骑】的无限攻击范围与同花色【杀】免次数持续至当前出牌阶段结束。【解烦】复用已登记技能。 [Card 规则说明](sources/card-anniversary-jie-han-dang.md) · [BWIKI 一将成名界韩当修订 32219](https://wiki.biligame.com/sgs/%E7%95%8C%E9%9F%A9%E5%BD%93)
- 界张嶷（一将成名）。蜀势力、5 体力，【怃戎】同时展示手牌后按牌名结算伤害或取牌，展示本身无需弃牌。【矢志】视为【杀】的【闪】造成伤害后回复体力。 [Card 规则说明](sources/card-anniversary-jie-zhang-ni.md) · [BWIKI 一将成名界张嶷修订 32234](https://wiki.biligame.com/sgs/%E7%95%8C%E5%BC%A0%E5%B6%B7)
- 界关兴张苞（一将成名）。蜀势力、4 体力，【父魂】用两张手牌转化普通【杀】，在自己的出牌阶段以此造成伤害后，本回合获得界【武圣】和界【咆哮】。【同心】使攻击范围加 2。 [Card 规则说明](sources/card-anniversary-jie-guan-xing-zhang-bao.md) · [BWIKI 一将成名界关兴张苞修订 51651](https://wiki.biligame.com/sgs/%E7%95%8C%E5%85%B3%E5%85%B4%E5%BC%A0%E8%8B%9E)
- 界张松（一将成名）。蜀势力、3 体力，【强识】沿用实际出牌阶段的同类别摸牌。【献图】固定摸二、交二，若受领者在该阶段没有造成伤害，张松失去 1 点体力。 [Card 规则说明](sources/card-anniversary-jie-zhang-song.md) · [BWIKI 一将成名界张松修订 54185](https://wiki.biligame.com/sgs/%E7%95%8C%E5%BC%A0%E6%9D%BE)
- 界陈群（一将成名）。魏势力、3 体力，【品第】按回合限制支付牌类别，按出牌阶段限制选择目标，选中受伤角色后切换自己的连环状态。【法恩】沿用已登记技能。 [Card 规则说明](sources/card-anniversary-jie-chen-qun.md) · [BWIKI 一将成名界陈群修订 49215](https://wiki.biligame.com/sgs/%E7%95%8C%E9%99%88%E7%BE%A4)
- 界步练师（一将成名）。吴势力、3 体力，【安恤】使两名目标的手牌数因转移而相等时回复体力，【追忆】按存活角色数摸牌。 [Card 规则说明](sources/card-anniversary-jie-bu-lian-shi.md) · [BWIKI 步练师修订 77795](https://wiki.biligame.com/sgs/index.php?title=%E6%AD%A5%E7%BB%83%E5%B8%88&oldid=77795)
- 界关平（一将成名）。蜀势力、4 体力，【竭忠】在出牌阶段开始时补手牌至体力上限。【龙吟】弃牌与原【杀】点数相同时可以恢复已用掉的【竭忠】次数。 [Card 规则说明](sources/card-anniversary-jie-guan-ping.md) · [BWIKI 界关平](https://wiki.biligame.com/sgs/%E7%95%8C%E5%85%B3%E5%B9%B3)
- 界于禁（一将成名）。魏势力、4 体力，【镇军】可在准备或结束阶段发动。若实弃牌均为非装备牌，于禁弃一张牌或令原目标立即摸等量牌。 [Card 规则说明](sources/card-anniversary-jie-yu-jin.md) · [BWIKI 镇军](https://wiki.biligame.com/sgs/%E9%95%87%E5%86%9B)
- 界钟繇（一将成名）。魏势力、3 体力。复用移动版【活墨】的每回合各基本牌名限一次，以及经典【佐定】的本出牌阶段全场无人受伤条件。 [BWIKI 钟繇界限突破](https://wiki.biligame.com/sgs/%E9%92%9F%E7%B9%87#%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B4%E7%89%88%E6%9C%AC) · [活墨](https://wiki.biligame.com/sgs/%E6%B4%BB%E5%A2%A8) · [佐定](https://wiki.biligame.com/sgs/%E4%BD%90%E5%AE%9A)
- 界沮授（一将成名）。群势力、3 体力。【渐营】跨回合比较前后两张实际使用的牌。【矢北】只在本回合首次和第二次受到伤害后结算。 [Card 规则说明](sources/card-anniversary-jie-ju-shou.md) · [BWIKI 沮授](https://wiki.biligame.com/sgs/%E6%B2%AE%E6%8E%88)
- 界徐盛（一将成名）。吴势力、4 体力。【破军】扣置的牌中若有装备牌，徐盛选择其中一张弃置。若有锦囊牌，徐盛摸一张牌。回合结束时，剩余牌回到原持有者手中。 [Card 规则说明](sources/card-anniversary-jie-xu-sheng.md) · [BWIKI 界徐盛，修订 32213](https://wiki.biligame.com/sgs/%E7%95%8C%E5%BE%90%E7%9B%9B)
- 界伏皇后（一将成名）。群势力、3 体力。【惴恐】沿用其他角色回合开始时的拼点规则。【求援】仅在成为【杀】的目标时发动，只有因未交牌而新增的目标不能响应此【杀】。 [Card 规则说明](sources/card-anniversary-jie-fu-huang-hou.md) · [BWIKI 界伏皇后，修订 9572](https://wiki.biligame.com/sgs/%E7%95%8C%E4%BC%8F%E7%9A%87%E5%90%8E)
- 界曹植（一将成名）。魏势力、3 体力。【落英】沿用经典版。【酒诗】每使用一张【酒】增加一次出牌阶段使用【杀】的额度，持续到曹植自己的回合结束。 [Card 规则说明](sources/card-anniversary-jie-cao-zhi.md) · [BWIKI 界曹植](https://wiki.biligame.com/sgs/界曹植)
- 界曹叡（一将成名）。魏势力、3 体力。【明鉴】的受赠者在其下个回合第一次造成伤害后，曹叡可以额外发动一次【恢拓】。 [Card 规则说明](sources/card-anniversary-jie-cao-rui.md) · [BWIKI 界曹叡](https://wiki.biligame.com/sgs/界曹叡)
- 界张春华（一将成名）。魏势力、3 体力。【绝情】可失去等量体力让此次伤害翻倍，此后造成的伤害视为失去体力。沿用经典【伤逝】。 [Card 规则说明](sources/card-anniversary-jie-zhang-chun-hua.md) · [BWIKI 界张春华](https://wiki.biligame.com/sgs/界张春华)
- 界刘封（一将成名）。蜀势力、4 体力。【陷嗣】沿用经典版的收取“逆”和其他角色移去两张“逆”对刘封用【杀】的规则。“逆”多于刘封当前体力值时，他也可以移去一张“逆”视为使用【杀】。 [Card 规则说明](sources/card-anniversary-jie-liu-feng.md) · [BWIKI 界刘封](https://wiki.biligame.com/sgs/界刘封)
- 界刘谌（一将成名）。蜀势力、4 体力。【战绝】在本阶段为刘谌累计摸到至少三张牌后失效。【勤王】让其他蜀势力角色依次选择是否交给他一张【杀】，这些【杀】在本回合发动【战绝】时保留。 [Card 规则说明](sources/card-anniversary-jie-liu-chen.md) · [BWIKI 界刘谌](https://wiki.biligame.com/sgs/界刘谌)
- 界司马朗（星火燎原·天梁）。魏势力、3 体力。【郡兵】以回合角色当前体力值为门槛，司马朗可选择是否回赠等量的牌。【去疾】令回复后仍受伤的目标各摸一张牌。 [Card 规则说明](sources/card-anniversary-jie-sima-lang.md) · [BWIKI 界司马朗](https://wiki.biligame.com/sgs/界司马朗)
- 界孙登（星火燎原·天府）。吴势力、4 体力。【匡弼】在出牌阶段开始时发动。孙登使用牌时，若有同花色的“匡弼”牌，移去一张，双方各摸一张牌。若无同花色的牌，随机移去一张，仅孙登摸一张牌。 [Card 规则说明](sources/card-anniversary-jie-sun-deng.md) · [BWIKI 界孙登](https://wiki.biligame.com/sgs/界孙登)
- 界满宠（一将成名、移动版）。两版均为魏势力、3 体力，【峻刑】【御策】规则一致。现有移动版条目已覆盖两版玩法。 [Card 规则说明](sources/mobile-boundary-man-chong.md) · [BWIKI 一将成名界满宠修订 58598](https://wiki.biligame.com/sgs/%E7%95%8C%E6%BB%A1%E5%AE%A0)
- 势颜良（移动）。Card 八人经典身份将池已收录本地势颜良，含【狭勇】和【急战】的连续同目标摸牌。「急战」牌的标记来源待百科补充。 [Card 规则说明](sources/card-shi-yan-liang.md) · [势颜良百科修订 41071](https://wiki.biligame.com/msgs/index.php?title=%E5%8A%BF%E9%A2%9C%E8%89%AF&oldid=41071)
- 势文丑（移动）。Card 八人经典身份将池收录群势力、4 体力的势文丑，采用 2026 年 11 月测试服的【绝行】【轮战】。 [Card 规则说明](sources/card-shi-wen-chou.md) · [势文丑百科条目](https://wiki.biligame.com/msgs/%E5%8A%BF%E6%96%87%E4%B8%91)
- 势典韦（移动）。Card 八人经典身份将池收录魏势力、5 体力的势典韦，采用 BWIKI 收录的爆料版【狂戟】【隳锐】。 [Card 规则说明](sources/card-shi-dian-wei.md) · [势典韦百科](https://wiki.biligame.com/msgs/%E5%8A%BF%E5%85%B8%E9%9F%A6)
- 势孙峻（移动海外服）。吴势力、3 体力，【凶图】每次发动后的下一次其他来源伤害使其摸两张。 [Card 规则说明](sources/card-overseas-shi-sun-jun.md) · [萌娘百科孙峻](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%AD%99%E5%B3%BB#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势邓艾（移动海外服）。魏势力、4 体力，【凿险】按一次消耗的蓄力判定 2、5、7 点三档。 [Card 规则说明](sources/card-overseas-shi-deng-ai.md) · [萌娘百科邓艾](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%82%93%E8%89%BE#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势邓艾（巅峰斗地主）。魏势力、4 体力，【屯田】消耗蓄力后令所选角色各摸一张牌，【凿险】按附注从弃牌堆取牌，【急袭】沿用已有技能。 [Card 规则说明](sources/card-peak-doudizhu-shi-deng-ai.md) · [萌娘百科邓艾注 9](https://mzh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%82%93%E8%89%BE#cite_note-qpd-9)
- 势陈到（移动海外服）。蜀势力、4 体力，【弘毅】开局 4 个「毅」，上限 5 个，按实际伤害点数累积。 [Card 规则说明](sources/card-overseas-shi-chen-dao.md) · [萌娘百科陈到](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%99%88%E5%88%B0#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势桓阶（移动海外服）。魏势力、4 体力，【共谋】换手后只由桓阶在本回合获得【奇策】，【正朔】沿用全员弃手牌、洗牌再摸四张。 [Card 规则说明](sources/card-overseas-shi-huan-jie.md) · [萌娘百科桓阶](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%A1%93%E9%98%B6#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势太史慈（移动海外服）。吴势力、4 体力，【战烈】的选项数上限为消耗「烈」数的一半，选摸牌时在【杀】结算后摸三张。 [Card 规则说明](sources/card-overseas-shi-tai-shi-ci.md) · [萌娘百科太史慈](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%A4%AA%E5%8F%B2%E6%85%88#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92025)
- 势曹真（移动海外服）。魏势力、4 体力，【伺锋】按顺序移去扣置牌，并以用牌的有效花色决定是否弃手牌。 [Card 规则说明](sources/card-overseas-shi-cao-zhen.md) · [萌娘百科曹真](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9B%B9%E7%9C%9F#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势孙綝（移动海外服）。吴势力、4 体力，【逆固】在同时承诺后结算交牌，【戮连】乘势的火焰伤害可选择任意存活角色。 [Card 规则说明](sources/card-overseas-shi-sun-chen.md) · [萌娘百科孙綝](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%AD%99%E7%B6%9D#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势陆郁生（移动海外服）。吴势力、3 体力，沿用【润微】，【霜怀】可在自己受到伤害时发动。 [Card 规则说明](sources/card-overseas-shi-lu-yu-sheng.md) · [萌娘百科陆郁生](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%99%86%E9%83%81%E7%94%9F#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92026)
- 势于吉（移动海外服）。群势力、3 体力，沿用【道转】，【符济】将展示牌按一人一张分配，交牌后手牌数为全场最少时摸两张。 [Card 规则说明](sources/card-overseas-shi-yu-ji.md) · [萌娘百科于吉](https://zh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E4%BA%8E%E5%90%89#%E7%A7%BB%E5%8A%A8%E7%89%88%EF%BC%88%E6%B5%B7%E5%A4%96%E6%9C%8D%EF%BC%89%E4%BF%AE%E6%94%B92025)
- 势钟会（春秋演墨）。魏势力、4 体力，首回合开始时获得四点蓄力，【挟志】溢出时按本次体力实际变化值增加两个上限。【迂难】觉醒时已有【克昌】则立即升级。 [Card 规则说明](sources/card-spring-autumn-shi-zhong-hui.md) · [萌娘百科钟会](https://zh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%92%9F%E4%BC%9A#2026%E7%89%88_2)
- 势张燕（春秋演墨）。群势力、4 体力，【飞径】沿一条路径逐人选牌并弃置，结算后可按弃牌颜色追加【杀】的目标。【骁戈】沿用移动版规则。 [Card 规则说明](sources/card-spring-autumn-shi-zhang-yan.md) · [萌娘百科张燕](https://zh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%BC%A0%E7%87%95#%E6%B3%A8%E9%87%8A)
- 势黄祖（春秋演墨）。群势力、4 体力，【断鞅】由黄祖选取本次进入弃牌堆的一张【杀】，在该阶段结束时使用。【鸱张】复用移动版规则。 [Card 规则说明](sources/card-spring-autumn-shi-huang-zu.md) · [萌娘百科黄祖注释](https://zh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E9%BB%84%E7%A5%96#%E6%B3%A8%E9%87%8A)
- 势庞羲（春秋演墨）。蜀势力、3 体力，以【匡襄】交换手牌后，若任一参与者失去最后的手牌，庞羲可执行【蓄业】的效果。【蓄业】复用已登记技能。 [Card 规则说明](sources/card-spring-autumn-shi-pang-xi.md) · [萌娘百科庞羲 2026 版](https://mzh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%BA%9E%E7%BE%B2#2026%E7%89%88)
- 势鲁肃（精英测试 III）。吴势力、3 体力，【好施】前两次因借牌失去最后的手牌时摸至四张。【缔盟】沿用已登记技能。 [Card 规则说明](sources/card-elite-iii-shi-lu-su.md) · [BWIKI 势鲁肃版本记录，修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E9%B2%81%E8%82%83)
- 势王昶（精英测试 I）。魏势力、3 体力。测试服与精英测试 I 合并登记，沿用移动版【开济】。【慑叛】可在成为基本牌或普通锦囊牌的目标后发动，置于牌堆顶的牌可以来自使用者的手牌、装备区或判定区。 [Card 规则说明](sources/card-elite-i-shi-wang-chang.md) · [BWIKI 势王昶修订 40483](https://wiki.biligame.com/msgs/index.php?title=武将修改相关记录页面（兵势篇）&oldid=40483#势王昶)
- 势王昶（精英测试 III）。魏势力、3 体力，【开济】按存活且曾进入濒死的人数给出目标上限，受益者摸到方块牌才使王昶摸一张。【慑叛】沿用已登记技能。 [Card 规则说明](sources/card-elite-iii-shi-wang-chang.md)
- 势孙韶（精英测试 I）。吴势力、4 体力，【筑墼】达成条件后可选择摸两张牌或回复 1 点体力。【敢决】沿用已登记技能。 [Card 规则说明](sources/card-elite-i-shi-sun-shao.md)
- 势杨弘（精英测试 I）。群势力、3 体力，【远谟】按原持有者实际减少的攻击范围人数摸牌。【间计】沿用移动版。 [Card 规则说明](sources/card-elite-i-shi-yang-hong.md)
- 势张燕（精英测试 I、II）。群势力、4 体力。【飞径】在精英测试 I 中不限选路次数，在精英测试 II 中每回合可选路一次。两版均沿用移动版的同时展示、依次弃置和【骁戈】。测试服原版与精英测试 I 合并登记，精英测试 III 由移动版收录。 [BWIKI 势张燕修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E5%BC%A0%E7%87%95)
- 势鲁肃（精英测试 II）。吴势力、3 体力。【好施】授权时，受益人的当前体力须不高于鲁肃。授权后体力变化不影响借牌，前两次借空手牌均补到四张。【缔盟】沿用移动版。 [BWIKI 势鲁肃修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E9%B2%81%E8%82%83)
- 势辛宪英（精英测试 I）。魏势力、3 体力。测试服原版、精英测试 I 和 II 合并登记。【诫节】仍限每名角色出牌阶段一次，本轮所见手牌的花色数独自最多时联动【清识】，没有每轮两次的上限。与移动版共用【清识】。 [BWIKI 势辛宪英修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E8%BE%9B%E5%AE%AA%E8%8B%B1)
- 势陆郁生（精英测试 I）。吴势力、3 体力。【润微】最多展示三张。失牌后每阶段至多再发动一次，阶段结束时弃置本人通过【润微】获得且仍在手里的牌。沿用移动版【霜怀】。 [BWIKI 势陆郁生修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E9%99%86%E9%83%81%E7%94%9F)
- 势孙峻（2025 年 6 月测试服）。吴势力、3 体力。【凶图】每个出牌阶段限一次，保留弃牌或支付费用造成伤害的选择。之后通过其他途径造成伤害没有额外摸牌或追加次数。沿用移动版【先率】。 [BWIKI 势孙峻修订 40483](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E5%AD%99%E5%B3%BB)
- 势国渊（精英测试 I、II、III）。魏势力、3 体力。三版共用移动版【清蹈】。前两版【修耕】分别记录至多两人、三人，手牌不足时补至记录值。第三版记录至多三人，手牌数等于记录值时摸两张牌且手牌上限加一。三版【陈赦】均为限定技，第一版要求同花色，后两版只需同颜色。 [Card 规则说明](sources/card-elite-shi-guo-yuan.md) · [BWIKI 势国渊修改记录，修订 40483](https://wiki.biligame.com/msgs/index.php?title=武将修改相关记录页面（兵势篇）&oldid=40483#势国渊)
- 势国渊（巅峰斗地主）。魏势力、3 体力，【清蹈】只从弃牌堆取符合要求的【闪】或【杀】，缺少时摸一张。【修耕】【陈赦】沿用移动版。 [Card 规则说明](sources/card-peak-doudizhu-shi-guo-yuan.md) · [萌娘百科国渊巅峰斗地主 2026 版](https://mzh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E5%9B%BD%E6%B8%8A#2026%E7%89%88)
- 势董昭（巅峰斗地主）。魏势力、3 体力，【妙略】的智囊从弃牌堆取得，受伤摸两张及开局获得【瞒天过海】沿用共用结算。【迎驾】复用移动版。 [Card 规则说明](sources/card-peak-doudizhu-shi-dong-zhao.md) · [萌娘百科董昭注 4](https://mzh.moegirl.org.cn/zh-hans/%E4%B8%89%E5%9B%BD%E6%9D%80:%E8%91%A3%E6%98%AD#cite_note-4)
- 势陈到（测试版）。蜀势力、4 体力。【弘毅】开局 2 枚「毅」，上限 4 枚，按造成或受到的伤害点数增加。 [Card 规则说明](sources/card-test-shi-chen-dao.md) · [BWIKI 兵势篇修改记录](https://wiki.biligame.com/msgs/武将修改相关记录页面（兵势篇）#势陈到)
- 势鲁肃（测试版、精英测试 I）。吴势力、3 体力。两版【好施】均补牌至体力上限，精英测试 I 限前两次。【缔盟】手牌差上限依次为已损失体力值和两张。 [测试版说明](sources/card-test-shi-lu-su.md) · [精英测试 I 说明](sources/card-elite-i-shi-lu-su.md) · [BWIKI 兵势篇修改记录](https://wiki.biligame.com/msgs/武将修改相关记录页面（兵势篇）#势鲁肃)
- 势于吉（精英测试 IV）。群势力、3 体力。历史回退版【符济】分牌后手牌数最少的于吉摸一张，使用「符济」【闪】的人结算后摸两张。 [Card 规则说明](sources/card-elite-iv-shi-yu-ji.md) · [BWIKI 兵势篇修改记录](https://wiki.biligame.com/msgs/武将修改相关记录页面（兵势篇）#势于吉)

## 荟萃经典版

图鉴沿用 SP 分组，规则取 BWIKI 经典栏。

- [纪灵](sources/card-ji-ling.md)（代汉涂高）。群，4 体力。【双刃】在出牌阶段开始时拼点，赢后按拼点对方的势力选择目标，没赢则本阶段不能使用【杀】。
- [蒋钦](sources/card-jiang-qin.md)（百战虎贲）。吴，4 体力。【尚义】依次私看手牌，可弃不同花色的黑色牌。【鸟翔】按每名目标的攻击范围判断需要几张【闪】。
- [甘夫人](sources/card-gan-fu-ren.md)（皇家贵胄）。蜀，3 体力。【神智】在准备阶段检查手牌数与体力值，【淑慎】按实际回复点数帮助其他角色。
- [蒋琬费祎](sources/card-jiang-wan-fei-yi.md)（匡鼎炎汉）。蜀，3 体力。【生息】在未造成伤害的回合结束阶段摸牌，【守成】可以帮助在回合外失去最后手牌的角色。
- [马腾](sources/card-ma-teng.md)（异军突起）。群，4 体力。【马术】复用已有距离规则。【雄异】与另一名角色各摸三张，复原后移除回复效果。
- [雷铜](sources/card-lei-tong.md)（百战虎贲）。蜀，4 体力。【溃击】将黑色基本牌作为【兵粮寸断】放入自己的判定区，摸牌后可选择高体力角色造成伤害。
- [陈武董袭](sources/card-chen-wu-dong-xi.md)（百战虎贲）。吴，4 体力。【断绁】先横置对方再横置自己。【奋命】在结束阶段依次处理连环角色的牌。
- [糜夫人](sources/card-mi-fu-ren.md)（皇家贵胄）。蜀，3 体力。【存嗣】可将【勇决】授予自己或另一名角色。【闺秀】在本人首个回合开始时摸牌，发动【存嗣】后回复体力。
- [李傕郭汜](sources/card-li-jue-guo-si.md)（文和乱武）。群，4 体力。【凶算】弃一张手牌后对所选角色造成伤害，摸三张牌。选其他角色时自己再失去 1 点体力。
- [臧霸](sources/card-zang-ba.md)（天下归心）。魏，4 体力。【横江】每受到 1 点伤害可降低当前回合角色的手牌上限，回合结束时根据其弃牌情况摸牌。
- [吴普](sources/card-wu-pu.md)（悬壶济世）。群，4 体力。【锻体】累计使用或打出牌的次数。【识草】先声明牌的类别，再从牌堆的一端摸牌。
- [宗预](sources/card-zong-yu.md)（纵横捭阖）。蜀，3 体力。【气傲】依次弃置使用者和自己的牌。【承赏】在用牌未造成伤害时查找同花色同点数的牌。
- [公孙度](sources/card-gongsun-du.md)（异军突起）。群，4 体力。【震泽】按手牌数和体力值的大小关系选择一组角色。【安辽】重铸一名角色的一张牌。
- [陈珪](sources/card-chen-gui.md)（天下归心）。群，3 体力。【营图】在上家或下家获得牌后取牌，再向另一侧交牌。【从势】在装备牌结算后比较装备数量。
- [张闿](sources/card-zhang-kai.md)（太平甲子）。群，4 体力。【相鼠】声明手牌数，可以弃置一张手牌隐藏数字，在对应出牌阶段结束时比较。
- [卫温诸葛直](sources/card-wei-wen-zhuge-zhi.md)（逐鹿天下）。吴，4 体力。【浮海】沿同一方向与相邻角色依次展示手牌，比较点数并结算弃牌和摸牌。
- [张嫙](sources/card-zhang-xuan.md)（才子佳人）。吴，4 体力。【同礼】比较本阶段用牌序号与手牌花色数，符合时追加效果。【奢葬】从牌堆底依次取得每种花色的牌。
- [向朗](sources/card-xiang-lang.md)（匡鼎炎汉）。蜀，3 体力。【勘集】展示手牌并按花色摸牌、跳过弃牌阶段。【愆正】重铸两张牌，符合类别条件时可在结算后获得来牌。
- [赵昂](sources/card-zhao-ang.md)（计将安出）。魏，初始体力 3，上限 4。【忠节】可救因失去体力而濒死的角色。【夙守】在出牌阶段开始时检查全场手牌数，失去体力摸牌，满足条件时可换牌。
- [卞玥](sources/card-bian-yue.md)（皇家贵胄）。魏，3 体力。【庇族】令手牌数相同者摸牌，目标重复时回复体力且本回合失效。【无胁】在自己的回合结束时交换手牌，再将自己手中的伤害牌置于牌堆底。
- [孔融](sources/card-kong-rong.md)（才子佳人）。群，3 体力。【名士】让手牌更多的伤害来源选择弃牌或减伤。【礼让】把自己本次被弃置的牌分给其他角色。
- [田丰](sources/card-tian-feng.md)（计将安出）。群，3 体力。【死谏】在失去最后手牌后可弃他人的牌。【随势】按濒死时的伤害来源及死亡角色的势力分别结算。
- [蔡瑁张允](sources/card-cai-mao-zhang-yun.md)（天下归心）。魏，4 体力。【连舟】横置自己及任选的等体力角色。【惊澜】在造成伤害后比较手牌数和体力值，结算弃牌、回复或无来源火焰伤害和摸牌。
- [董承](sources/card-dong-cheng.md)（中原狼烟）。群，4 体力。【血诏】弃一张手牌后按自选顺序询问其他角色。交牌者摸牌并增加董承本阶段出杀次数，拒绝者本阶段不能响应董承使用的牌。

## 按渠道核对的 40 项武将

优先补各渠道都未收录的武将，再核对已有人物的其他版本。共用同一套技能规则的版本复用现有实现。

| 渠道 | 本批范围 |
| --- | --- |
| 一将成名（15） | 陈式、司马孚、陈泰、段巧笑、郤正、骆统、王悦、王桃、吴班、薛灵芸、陈矫、卞喜、曹安民、董绾、费曜 |
| 移动版（13） | 邴原、苏越、星马岱、界郭皇后、崔琰毛玠、星王朗、彻里吉、司马伷、孟达、SP 孙策、骥张辽、骥乐进、骥李典 |
| OL（12） | 皇甫嵩、界钟会、王皑、族荀灌、曹金玉、裴秀、刘晔、族陆郁生、谋张让、张曼成、闪朱儁、闪刘宏 |

表中 40 项均已按所列版本入池。

- 裴秀已收录移动版。OL 版为魏势力、4 体力，已接入【茂著】补花色与开图、【尽览】十六州行走与 64 城即时效果、【采风】每图换牌。已接入回合结束选技、下回合到期和 80/80 项州城技能。[规则和地图依据](sources/ol-pei-xiu.md)

OL 闪刘宏为群势力、4 体力，归入江山如故。【朝争】发起议事，【甚宠】授予【飞扬】【跋扈】并分别记录受技者与击杀者的后续效果，【聚敛】由主公技资格控制。[规则和版本依据](sources/shan-liu-hong.md)

OL 闪朱儁为群势力、4 体力，归入江山如故。【分敌】限制唯一目标使用或打出的牌，造成伤害后收回符合条件的展示牌。【拒降】可弃置摸牌阶段外的收获，给当前回合角色增加出杀次数。[规则和版本依据](sources/shan-zhu-jun.md)

OL 谋张让为群势力、3 体力。【赂存】每轮基本牌和普通锦囊各有一次额度，记录牌名并向目标收“赂”。【蜕生】可在准备阶段或濒死时重置牌名，选存牌或取牌并回复体力。[规则和版本依据](sources/mou-zhang-rang.md)

OL 族陆郁生为吴势力、3 体力。【拾昔】按花色记录单目标普通锦囊。【坚白】按类别保留一种花色的牌，回合结束时按交出牌的实际保留次数摸牌。【泽烈】在同族角色失去最后一张场上牌后发动。[规则和版本依据](sources/clan-lu-yu-sheng.md)

OL 皇甫嵩为群势力、4 体力。【焰靖】在火焰伤害结算后按目标体力确定双方跳过的阶段。【奋钺】在每个实际回合结束时检查受伤与属性伤害记录，在摸牌和使用牌之间转换。[规则和版本依据](sources/ol-huangfu-song.md)

移动版骥张辽为魏势力、4 体力。【冲垒】限制手牌用途，响应结算后按本阶段的剩余次数获得手牌。【荡势】按本轮全场选择弃牌的次数计算费用。三名骥将共用【合御】的阵营和在场判定。[规则和版本依据](sources/mobile-ji-zhang-liao.md)

移动版骥乐进为魏势力、4 体力。【陷坚】能把结算后的实体【杀】放在目标的空装备栏，【折锐】由持有者选择效果，失牌时逐张结算伤害，【合御】复用骥将的阵营判定。[规则和版本依据](sources/mobile-ji-yue-jin.md)

移动版骥李典为魏势力、3 体力。【断津】核对本回合的实际用牌记录，【慨公】与牌堆底交换手牌，【合御】按同阵营的在场武将生效。[规则和版本依据](sources/mobile-ji-li-dian.md)

移动版 SP 孙策为群势力、4 体力。与无双模式共用【连讨】，由目标选色，再将对应手牌依次当【决斗】使用。保留原有吴势力孙策。[规则和版本依据](sources/mobile-sp-sun-ce.md)

移动版孟达为群势力、4 体力。【积戾】采用本轮未选过的 0、1、2，结束阶段按指定目标的次数结算。【恃术】按实际获得的整批牌判断弃置或回赠。保留 OL 孟达的【苟得】。[规则和版本依据](sources/mobile-meng-da.md)

移动版司马伷为魏势力、4 体力。【避锋】取消自己作为目标，整张牌结算后按其他角色是否直接响应摸牌或失去体力。【宿望】采用身份模式的累计伤害不超过 1 点。保留晋势力 OL 司马伷的【才望】【纳降】。[规则和版本依据](sources/mobile-sima-zhou.md)

移动版星王朗为群势力、4 体力。【负隅】对单目标用牌发起拼点，按用牌者胜负追加结算或令牌无效。【瞻势】可参与自己或他人的拼点，每选中一名胜者摸三张牌。保留 OL 王朗的【鼓舌】【激词】。[规则和版本依据](sources/mobile-star-wang-lang.md)

移动版星马岱为群势力、4 体力。【隐锋】在伤害时选择禁疗或让受伤者收牌并在结算后减上限。【陇骁】按上限变化事件摸牌，并按双方已损失体力比较用牌次数。【决仇】按【马术】修正后的距离结算。[规则和版本依据](sources/mobile-star-ma-dai.md)

OL 刘晔为魏势力、3 体力。【平垣】可安置或移动【霹雳车】，有车时也能视为使用【杀】。【料意】按当前回合角色分别记录发动次数。官渡版的【破橹】【筹略】及其装备规则独立保留。[规则和版本依据](sources/ol-liu-ye.md)

移动版裴秀为群势力、3 体力。【行图】比较本人前后两张实际用牌的点数，【爵制】弃置至少两张牌，按点数和对 13 的余数从牌堆随机取牌。此版本不计入 OL 项。[规则和版本依据](sources/mobile-pei-xiu.md)

移动版崔琰毛玠为魏势力、3 体力的双将，与单将崔琰分开登记。【征辟】从目标区域取牌后等量交还，每名目标首次选三增加后续目标上限。【奉迎】令受益人攻击范围内的其他角色分别对其使用【无中生有】，受益人体力上限最高时双将获得额外回合。[规则和版本依据](sources/mobile-cui-yan-mao-jie.md)

OL 张曼成为群势力、4 体力。【狂信】失去体力后摸牌并展示手牌，结束阶段调整体力。【雷噬】按上次实际展示数量限制判定次数，异花色时展示手牌，指定本回合下一次判定牌。[规则和版本依据](sources/ol-zhang-man-cheng.md)

OL 曹金玉为魏势力、3 体力。【春晖】在收到黑色手牌后记录本回合的弃牌条件，【夏晟】复用山河同名技能，【秋暮】进入濒死时改写一项技能的颜色。[规则和版本依据](sources/ol-cao-jin-yu.md)

OL 族荀灌为群势力、3 体力。【遁迹】交换本回合首张黑色用牌，【云影】在每个结束阶段检查上次换牌的角色，【蹈节】与族荀谌共用。[规则和版本依据](sources/clan-xun-guan.md)

OL 王皑为魏势力、4 体力。【勤励】在准备阶段和每受到一点伤害后摸牌。每回合结束时可将手中的全部“勤励”牌置入弃牌堆，对回合角色造成伤害。若因此失去全部手牌，伤害按置入张数计算。[规则和版本依据](sources/ol-wang-ai.md)

移动版彻里吉为群势力、4 体力。【驱乘】让彻里吉无视距离向上家或下家出【杀】，单目标【杀】未造成伤害时沿原方向追杀。【羌勇】按本回合实际用【杀】的次数弃置受伤角色的牌，弃牌后若其没有手牌，伤害加一。[规则和版本依据](sources/mobile-che-li-ji.md)

移动版苏越为魏势力、4 体力。【筑殿】可重铸或放置牌。持有“筑殿”牌的角色获得【罗材】，可亮出牌堆顶的牌，按牌名或点数取牌。场上每有一名角色拥有【罗材】，苏越的手牌上限和摸牌阶段摸牌数各加一。[规则和版本依据](sources/mobile-su-yue.md)

移动版邴原为群势力、3 体力。【秉德】弃一张牌后选花色，按本出牌阶段使用过的该花色牌数摸牌。若与弃牌同花色，可再次发动，但须另选花色。【清滔】可在摸牌阶段结束时重铸一张牌，本回合未在该时点发动过则可在结束阶段发动。[规则和版本依据](sources/mobile-bing-yuan.md)

费曜为魏势力、4 体力。【镇锋】在其他角色的回合内猜其用牌后剩余手牌中同类别的张数。猜对按连续次数摸牌并出【杀】，猜错两张及以上由用牌人反向出【杀】。[规则和版本依据](sources/card-fei-yao.md)

董绾为群势力、3 体力。【生妒】给其他角色加标记，按其摸牌阶段实际摸牌数和标记数的乘积摸牌。【介绫】用两张不同花色的手牌当【杀】，逐个目标结算失去体力或加标记。[规则和版本依据](sources/card-dong-wan.md)

曹安民为魏势力、4 体力。【险卫】在准备阶段废除一个装备栏，按剩余栏数摸牌，再令一名其他角色使用对应的装备。全部废除后增加两点体力上限，与其余角色互相视为在攻击范围内。[规则和版本依据](sources/card-cao-an-min.md)

卞喜为魏势力、4 体力。【钝袭】在使用伤害牌时给目标加“钝”。有“钝”的角色使用基本牌或锦囊牌指定唯一目标时，消耗一个标记并随机确定合法目标。[规则和版本依据](sources/card-bian-xi.md)

薛灵芸为魏势力、3 体力，【霞泪】私看并取牌，【暗织】红判重置次数，黑判可选一名非当前回合角色获得两张本回合入弃的牌。[规则和版本依据](sources/card-xue-ling-yun.md)

吴班为蜀势力、4 体力，【诱战】按失牌次数摸牌和累加下一次伤害，在结束阶段补偿未受伤的失牌者。[规则和版本依据](sources/card-wu-ban.md)

王悦、王桃均为蜀势力、3 体力。二人共用【护关】，王悦另有【鸣鸾】，王桃另有【摇佩】。[规则和版本依据](sources/card-wang-sisters.md)

八人经典身份将池中的司马孚保留移动版【蹒襄】【臣节】，另收录一将成名【备预】【督持】。两个版本共用人物身份，可按技能区分。[移动版规则](sources/card-sima-fu-panxiang.md) · [一将成名规则](sources/anniversary-sima-fu.md)

Card 八人经典身份将池已收录蜀势力、3 体力的陈式，采用百科记载的【擎北】机制。 [Card 规则说明](sources/card-chen-shi-qingbei.md) · [陈式百科条目](https://wiki.biligame.com/sgs/%E9%99%88%E5%BC%8F)

Card 八人经典身份将池已收录一将成名 2023 版陈泰，魏势力、4 体力。【救陷】重铸向上取整的一半手牌后使用虚拟【决斗】，【沉勇】按本回合实际用过的牌类别数摸牌。 [Card 规则说明](sources/card-chen-tai.md) · [BWIKI 陈泰](https://wiki.biligame.com/sgs/%E9%99%88%E6%B3%B0)

Card 八人经典身份将池已收录段巧笑的原版【彩妆】【华衣】。【彩妆】以实际弃牌张数为目标，逐张摸牌至手牌达到对应花色种数。 [Card 规则说明](sources/card-duan-qiao-xiao-huayi.md) · [段巧笑百科条目](https://wiki.biligame.com/sgs/%E6%AE%B5%E5%B7%A7%E7%AC%91)

Card 八人经典身份将池已收录一将成名 2024 版郤正，蜀势力、3 体力。【耽意】按与上一张实际用牌共有的目标数摸牌，【文灿】让至多两名当前体力不同的其他角色取舍弃牌与本回合用牌许可。 [Card 规则说明](sources/card-xi-zheng.md) · [BWIKI 郤正](https://wiki.biligame.com/sgs/%E9%83%A4%E6%AD%A3)

Card 八人经典身份将池已收录一将成名 2022 版骆统，吴势力、3 体力。【进谏】交替改变造成与受到的伤害，【仁政】在伤害曾被减少或防止的结算结束后摸两张牌。 [Card 规则说明](sources/card-luo-tong-jinjian.md) · [BWIKI 骆统](https://wiki.biligame.com/sgs/%E9%AA%86%E7%BB%9F)

Card 八人经典身份将池已收录一将成名 2023 版陈矫，魏势力、3 体力。【协守】减手牌上限后由受伤者选择回复或复原摸牌，【清严】遇其他角色的黑色牌时按手牌数结算，【弃子】限制远距离用【桃】救援。 [Card 规则说明](sources/card-chen-jiao.md) · [BWIKI 陈矫](https://wiki.biligame.com/sgs/%E9%99%88%E7%9F%AB)

## 当前几个独立版本的规则入口

| 人物/规则族 | 当前说明 |
| --- | --- |
| SP 赵云 | [龙胆转换来源与冲阵对抗主体](generals/SP_ZHAO_YUN.md) |
| 张角 | [经典、界与国战判定规则](generals/ZHANG_JIAO_JUDGMENT_MIGRATION.md) |
| 神关羽 | [经典武神与武魂](generals/CLASSIC_SHEN_GUAN_YU.md)；OL 版独立配置 |
| 曹丕 | [当前经典身份定义](generals/CLASSIC_CAO_PI.md) |
| 风林山人物 | [来源与当前配置定位](generals/CLASSIC_FENG_LIN_SHAN_REMAINS.md) |

规则文件位置由[人物模块说明](../CHARACTER_MODULES.md)定位。[运行时](skill-composition/RUNTIME.md)说明字段与执行边界。具体裁定仍以对应合同的来源和明确工程默认为准，不把人物注册或某次测试结果替代规则证据。
