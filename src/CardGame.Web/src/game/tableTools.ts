import type { BattleCue, CardSnapshot, GameSnapshot, PlayerSnapshot } from './protocol.ts'
import type { DecisionState } from './decision.ts'

type Category = { categoryName:string }
const byName = new Intl.Collator('zh-CN', {numeric:true})
const suit = {Spade:'♠', Heart:'♥', Club:'♣', Diamond:'♦', None:''}

// Only the IDs of cards still in this player's hand have a position. Newly
// drawn cards stay at the end in the server's original dealing order.
export function orderedHand(cards: CardSnapshot[], order: number[]) {
  if (!order.length) return cards
  const positions = new Map(order.map((id,i) => [id,i]))
  return [...cards].sort((a,b) => (positions.get(a.id) ?? order.length) - (positions.get(b.id) ?? order.length))
}

export function sortedIds(cards: CardSnapshot[], catalog: ReadonlyMap<string, Category>) {
  const category = (c:CardSnapshot) => catalog.get(c.kind)?.categoryName ?? ''
  return [...cards].sort((a,b) => byName.compare(category(a),category(b)) ||
    byName.compare(a.displayName,b.displayName) || byName.compare(suit[a.suit],suit[b.suit]) ||
    a.rank - b.rank).map(c => c.id)
}

export function movedIds(cards:CardSnapshot[], source:number, target:number) {
  const ids = cards.map(c => c.id)
  const from = ids.indexOf(source)
  const to = ids.indexOf(target)
  if (from >= 0 && to >= 0 && from !== to) ids.splice(to,0,...ids.splice(from,1))
  return ids
}

export function canMarkIdentity(p:PlayerSnapshot, viewer:number, game?: GameSnapshot) {
  return !!game && game.status !== 'Completed' && (!game.modeKind || game.modeKind === 'Identity') &&
    p.seat !== viewer && p.isAlive && !p.teamId && !p.isRoleRevealed && !p.role
}

export function canQuickConfirm(state:DecisionState) {
  const action = state.selectedAction
  if (!state.canConfirm || !action || !state.prompt || state.staged || state.deckOrder ||
      state.selectedCards.length > 1 || state.selectedTargets.length > 1 || action.maxCards || action.maxTargets ||
      action.isDecline || ['UseEquipmentEffect','UseProgramSkill','DiscardCards','Recast','EndPlay'].includes(action.kind)) return false
  if (!['PlayCard','RespondDodge','RespondSlash','RescueDying','Nullification',
    'FireAttackReveal','FireAttackDiscard'].includes(state.prompt.kind)) return false
  // A one-target subset of a legal multi-target play is still a draft.
  return !state.actions.some(other => other.kind === action.kind && other.fixedTargetSeats.length > 1 &&
    other.fixedCardIds.length === action.fixedCardIds.length && action.fixedCardIds.every(id => other.fixedCardIds.includes(id)))
}

export const reportCategories: Record<string, string[]> = {
  '用牌 / 响应':['Card','Response','Judgment','CardTransfer','CardDiscard','CardRemoved','PublicReveal','LightningTransfer','FireAttackResult'],
  '伤害 / 回复':['Damage','Recovery','HpLoss','Dying','Rescued','Death','ChainPropagation'],
  '技能 / 装备':['Skill','Weapon','ChainState','FaceState'],
  '回合 / 摸弃':['Turn','Draw','Discard'],
  '规则 / 终局':['Stage','Victory','GameOver','DuelNotice'],
}

// A background history read can fill a gap after a newer contact. Never
// replay the prefix visually, or splice a restored game into an older log.
export function appendPublicLog(previous:BattleCue[], fresh:BattleCue[]) {
  const last = previous.at(-1), latest = fresh.at(-1)
  if (!last || !latest || latest.sequence < last.sequence || latest.revision < last.revision)
    return fresh.slice(-400)
  if (previous.length === last.sequence - previous[0].sequence + 1 && fresh[0].sequence >= previous[0].sequence) {
    const incoming = fresh.filter(c => c.sequence > last.sequence)
    return incoming.length ? [...previous,...incoming].slice(-400) : previous
  }
  const known = new Set(previous.map(c => c.sequence))
  const incoming = fresh.filter(c => c.sequence > latest.sequence - 400 && !known.has(c.sequence))
  return incoming.length ? [...previous, ...incoming].sort((a,b) => a.sequence - b.sequence).slice(-400) : previous
}
