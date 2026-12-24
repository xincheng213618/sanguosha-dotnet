import { displaySeat } from './board.ts'
import { suits } from './materials.ts'
import type { CardSnapshot, GameSnapshot, PlayerSnapshot } from './protocol.ts'

const judgments: Record<string, string> = { Indulgence:'乐不思蜀', SupplyShortage:'兵粮寸断', Lightning:'闪电' }
const controls = {
  BasicHandOnly:'手牌只能使用基本牌', TrickHandOnly:'手牌只能使用锦囊牌', EquipmentHandOnly:'手牌只能使用装备牌',
  SkillsInvalid:'武将技能失效', CannotRespond:'不能响应其他角色',
}
const categories = { Basic:'基本牌', Trick:'锦囊牌', Equipment:'装备牌', InstantTrick:'普通锦囊牌' }
const predicted: Record<string,string> = { basic:'基本牌', trick:'锦囊牌', equipment:'装备牌', red:'红色', black:'黑色' }
const markerNames: Record<string,string> = {
  Rage:'怒', ShenwuPoison:'蛇毒', QihuiBasic:'诲基', QihuiTrick:'诲锦', QihuiEquipment:'诲装',
}
const markerDetails: Record<string,string> = {
  Lie:'受到伤害时移除一枚，防止此次伤害。',
  ShenwuPoison:'回合开始时弃置等量牌或失去等量体力，再移去一枚蛇毒。',
  Zi:'摸牌阶段结束时移除，执行一个额外的摸牌阶段。',
}

export function markerText(m:NonNullable<PlayerSnapshot['markers']>[number]) {
  const title = m.name + ' × ' + m.count
  const detail = markerDetails[m.kind]
  return {glyph:markerNames[m.kind] || m.name[0],label:detail ? title + '　' + detail : title}
}

export function judgmentMark(c:CardSnapshot) {
  const slot = c.qinJudgmentSlot
  if (slot) return {glyph:'琴',label:'琴 · 占据【' + (judgments[slot] || '判定牌') + '】副区域，不执行判定'}
  return {glyph:judgments[c.kind]?.[0] ?? c.displayName[0],label:c.displayName}
}

/** Facts only. Selection and payments continue to follow the server's legal actions. */
export function playerNotes(p:PlayerSnapshot, viewer:number, game?:GameSnapshot) {
  const notes: {glyph:string; title:string; detail:string}[] = []
  function add(glyph:string, title:string, detail:string) { notes.push({glyph,title,detail}) }
  if (p.wenheChampionMarkUsed) add('志','志在必得','已使用，本局不能再次发动。')
  if (p.hasAlcoholEffect) add('酒', '酒效 +' + (p.alcoholDamageBonus ?? 1), '下一张【杀】增加伤害，使用后或回合结束时清除。')
  if (p.mouCaoPiControls?.length) {
    const imposed = new Set(p.mouCaoPiControls.map(c => controls[c.kind]))
    add('逐','放逐 · ' + [...imposed].join('、'),'持续至下个实际回合结束。手牌使用限制不禁止弃牌或单纯打出。')
  }
  if (p.issuedPlayPhaseUseProhibitions?.length)
    add('禁','本阶段不能使用牌','打出牌不受影响，出牌阶段结束后解除。')
  const restricted = p.turnHandCategoryRestrictions?.filter(r => r.turnNumber === game?.turnNumber && r.turnSeat === game.currentSeat)
  if (restricted?.length) {
    const names = new Set(restricted.map(r => categories[r.category]))
    add('限','本回合手牌限制 · ' + [...names].join('、'),'不能使用、打出或自行弃置这些类别的手牌。')
  }
  for (const actualTurn of [false,true]) {
    const allowed = p.issuedPlayPhaseSuitUseAllowances?.filter(a => (a.expiry === 'ActualTurnEnd') === actualTurn)
    if (!allowed?.length) continue
    const signs = [...new Set(allowed.flatMap(a => a.suits.map(s => suits[s])))].join('、')
    add('通',signs + ' 无距离和次数限制','其他使用条件仍适用，' + (actualTurn ? '本回合' : '本出牌阶段') + '结束后解除。')
  }
  if (p.beneficiarySuitShields?.length) {
    const signs = [...new Set(p.beneficiarySuitShields.map(s => suits[s.suit]))].join('、')
    add('护',signs + ' 保护','其他角色的这些花色牌不能指定此角色，直到此角色的下个回合开始。')
  }
  if (p.deferredHandAlignments?.length) {
    const due = p.deferredHandAlignments.map(a =>
      (a.dueKind === 'SourceCurrentTurnEnd' ? '本回合' : '下次实际回合') + '结束时，与 ' +
      displaySeat(a.source.ownerSeat,game?.tableOrder) + ' 号位当时的手牌数对齐，摸牌至多到五张。')
    add('齐','待对齐 × ' + due.length,due.join(' '))
  }
  for (const f of game?.friendPredictions ?? []) {
    if (f.ownerSeat !== p.seat || (!f.revealed && p.seat !== viewer)) continue
    const rest = f.values.slice(f.index).map(v => predicted[v] ?? v).join(' → ')
    add('策','演策 · ' + (f.revealed ? '已公开' : '仅自己可见'),
      '已验证 ' + f.index + '/' + f.values.length + '，正确 ' + f.correct + '。' + (rest ? '剩余预测　' + rest : '已全部验证。'))
  }
  return notes
}

export function handNotes(game: GameSnapshot | undefined, owner: PlayerSnapshot) {
  const prohibited = new Set(game?.turnProhibitedPhysicalCards?.filter(c => c.recipientSeat === owner.seat &&
    c.turnNumber === game.turnNumber && c.turnSeat === game.currentSeat).flatMap(c => c.cardIds))
  const notes = new Map<number,string>()
  for (const card of owner.hand) {
    const marks = new Set(owner.originalHandEntities?.filter(s => s.cardIds?.includes(card.id)).map(s => s.name))
    if (card.skillMarkLabel) marks.add(card.skillMarkLabel)
    if (card.publicHandOwnerSeat === owner.seat) marks.add('明牌')
    if (prohibited.has(card.id)) marks.add('本回合不能使用或打出')
    if (marks.size) notes.set(card.id,[...marks].join(' · '))
  }
  return notes
}
