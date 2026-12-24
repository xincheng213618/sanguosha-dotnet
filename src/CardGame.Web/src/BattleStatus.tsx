import { Flag, Trophy } from 'lucide-react'
import { Modal } from './Controls'
import { Rules } from './Library'
import { Countdown, TacticIcon } from './BattleMarket'
import { affiliation, displaySeat, factionName, orderedPlayers, seatTitle, teamName } from './game/board'
import type { GameSnapshot, RoomView } from './game/protocol'

const guandu: Record<string, [string, string]> = {
  TenWinsTenLosses: ['十胜十败', '全场每第十张使用的牌，若为基本牌或非延时锦囊，对结算后仍合法的原目标再生效一次。'],
  WuchaoFire: ['火烧乌巢', '普通伤害改为火焰伤害。'],
  GrainShortage: ['粮草匮乏', '摸牌阶段少摸一张。用牌造成伤害后摸一张，每张牌限一次。'],
  SlayTheGenerals: ['斩颜良诛文丑', '回合开始时，选择另一名角色并视为向其使用决斗，否则失去一点体力。'],
  HoldTheLine: ['坚守待战', '可以将杀当闪使用或打出。每轮首次这样做，下个弃牌阶段手牌上限减一。'],
  Standoff: ['两军相持', '前四轮，手牌上限增加当前轮数。从第五轮起，自己回合首次使用杀的伤害加一。'],
  SlowAdvance: ['徐图缓进', '本回合出牌阶段没有使用或打出杀，下回合摸牌阶段多摸一张。'],
  Underdog: ['以弱胜强', '受伤者体力高于伤害来源时，伤害加一。'],
  Arrogance: ['恃宠而骄', '结束阶段，体力全场唯一最多者弃一张牌。结算后手牌最多者失去一点体力，并列也生效。'],
}
const wenhe: Record<string, [string, string]> = {
  Chaos: ['乱武', '从一名随机角色起，依次对距离最近的其他角色使用杀，否则失去一点体力。'],
  Bounty: ['重赏', '本轮击杀其他角色时，增加体力上限和摸牌的奖励翻倍。'],
  LastStand: ['破釜沉舟', '回合开始时，当前角色失去一点体力并摸三张牌。'],
  Equipment: ['横刀跃马', '每个回合结束时，装备最少的角色各失去一点体力，并随机置入一件装备。'],
  Sweep: ['横扫千军', '本轮所有伤害加一。'],
  Famine: ['饿莩载道', '本轮结束时，手牌最少的角色各失去等同于轮数的体力。'],
  Poison: ['宴安鸩毒', '本轮桃视为毒。毒正面朝上离开手牌时，原持有者失去一点体力。'],
}

type Props = { game: GameSnapshot; view: RoomView }

function eventRule({game, view}: Props) {
  if (game.guanduActivity) {
    const {event} = game.guanduActivity
    if (event === 'HoldTheLine' && view.room.modeId.includes('2026'))
      return ['坚守待战', '可以将杀当闪使用或打出。每次转换成功后，本回合手牌上限减一。']
    return guandu[event]
  }
  if (game.wenheRule) return wenhe[game.wenheRule.rule]
}

export function BattleStatus({game, view, show}: Props & {show: () => void}) {
  const self = game.players.find(p => p.seat === view.viewerSeat)!
  const event = eventRule({game, view})
  const standing = game.dragonBoatStandings
  const aspiration = game.wenheAspiration
  const shop = game.wushuang
  const national = game.modeKind === 'NationalWarLite'
  const own = affiliation(self, view.viewerSeat, game, view.room)
  const situation = game.guanduActivity ?? game.wenheRule
  const teams = [...new Set(game.players.flatMap(p => p.teamId ?? []))]
  const alive = game.players.filter(p => p.isAlive)
  if (shop) return <button className="battle-status duel-match-clock" onClick={show} aria-label="查看战场情报"
    title="比赛剩余时间 · 查看战场情报">
    <Countdown running={!!view.clockRunning} label="比赛剩余时间" milliseconds={shop.remainingMilliseconds}/>
  </button>
  if (!situation && !standing && !national && !teams.length && !view.nian && !view.stageText && game.modeKind !== 'Survival') return null
  return <button className="battle-status" onClick={show} aria-label="查看战场情报">
    {view.stageText && <span>{view.stageText}</span>}
    {standing ? [...standing].sort((a,b) => a.rank - b.rank).map(t =>
      <span key={t.teamId} className={t.teamId === self.teamId ? 'own' : ''}>
        {t.teamId === self.teamId && <Trophy size={14}/>}{teamName(t.teamId, game, view.room)} {t.treasures}/12
      </span>) : <>
      {own && <span className="own"><Flag size={14}/>{own}</span>}
      {situation && <span>第 {situation.roundNumber} 轮 · {event?.[0]}</span>}
      {game.guanduActivity && <span>{game.guanduActivity.humanRole === 'Commander' ? '主帅' : '部将'}</span>}
      {aspiration && <span>目标前 {aspiration.goalRank} 名</span>}
      {view.nian && <>
        <span>可复活 {view.nian.remainingRevives}/{view.nian.sharedRevives} 次</span>
        <Countdown running={!!view.clockRunning} milliseconds={view.nian.remainingMilliseconds} label="挑战倒计时"/>
      </>}
      {national && <span>已亮将 {alive.filter(p => p.isGeneralPublic || p.isSecondaryGeneralPublic).length} 人</span>}
      {teams.length && !situation ? teams.map(id => <span key={id}>{teamName(id, game, view.room)} {alive.filter(p => p.teamId === id).length}</span>) :
        <span>存活 {alive.length}/{game.players.length}</span>}
    </>}
  </button>
}

export function BattleRules({game, view, close}: Props & {close: () => void}) {
  const activity = eventRule({game, view})
  const me = game.players.find(p => p.seat === view.viewerSeat)!
  const commander = game.guanduActivity
  const aspiration = game.wenheAspiration
  const shop = game.wushuang
  if (!shop && (!game.modeKind || game.modeKind === 'Identity') && !view.nian && !view.stageText)
    return <Rules close={close} modeId={view.room.modeId} view={view}/>
  return <Modal title={view.room.modeName} close={close} size={shop ? 'ws-intel' : ''}>
    <div className="battle-guide">
      {view.stageText && <h3>{view.stageText}</h3>}
      {activity && <section><h3>{activity[0]}</h3><p>{activity[1]}</p></section>}
      {view.nian && <p>复活次数全队共享。剩余 {view.nian.remainingRevives} 次，共 {view.nian.sharedRevives} 次。</p>}
      {commander && <p>己方主帅 {displaySeat(commander.playerCommanderSeat, game.tableOrder)} 号位，敌方主帅 {displaySeat(commander.opponentCommanderSeat, game.tableOrder)} 号位。
        {commander.deckExhausted && '牌堆已耗尽。'}</p>}
      {aspiration && <p>本局目标前 {aspiration.goalRank} 名。
        {aspiration.championMarkUsed ? '已使用夺魁标记。' : aspiration.canUseChampionMark && '可以使用夺魁标记。'}</p>}
      {game.modeKind === 'NationalWarLite' && <p>你的势力为{factionName(me.factionId) || '未定'}。
        主副将分别暗置。可亮将时，选择对应的亮将操作公开武将和势力。</p>}
      {game.dragonBoatStandings && <p>与同船队友争夺宝物，按队伍累计宝物排名。</p>}
      {shop && <section><h3>对局</h3>
        <p>先手 {displaySeat(shop.firstNormalSeat, game.tableOrder)} 号位　剩余牌 {game.drawPileCount}　弃牌堆 {game.discardPileCount}
          {shop.remainingTurns != null && <>　剩余 {shop.remainingTurns} 个行动回合</>}</p>
        <p>虎符 {shop.tokens}　免费刷新 {shop.freeRerolls} 次　额外技能 {shop.extraSkillIds.length}/{shop.extraSkillCapacity}</p>
        <h3>所持战法</h3>
        {!shop.tacticIds.length && <p>尚未选择战法</p>}
        {shop.tacticIds.map(id => {
          const t = view.wushuangTactics?.find(t => t.id === id)
          return <p key={id}>{t && <TacticIcon id={id} quality={t.quality}/>}<b>{t?.name ?? '战法 ' + id}</b>　{t?.description}</p>
        })}
        <p>点击左下角虎符可预览商店。每个自然回合结束后双方依次购买，每人 20 秒。收起商店时继续计时。</p>
      </section>}
      <h3>战场席位</h3>
      {orderedPlayers(game).map(p => <div className="battle-row" key={p.seat}>
        <span>{displaySeat(p.seat, game.tableOrder)} 号</span><b>{seatTitle(p, view.viewerSeat, game.tableOrder)}</b>
        <span>{affiliation(p, view.viewerSeat, game, view.room) || '未公开'}</span>
        <span>{p.isResting ? '休整' : p.isAlive ? '存活' : '阵亡'}</span>
      </div>)}
      <p>点击或拖动手牌选择目标，确认后提交。数字键 1–9 选牌，Enter 确认，Esc 撤销，Ctrl + Enter 结束出牌。</p>
    </div>
  </Modal>
}
