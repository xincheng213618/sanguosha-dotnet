import { unique, validMaterials, type Material } from './materials.ts'
import type { LanAction, PlayerSnapshot } from './protocol.ts'

/** A skill button can cover native single-card uses and paid skill commands.
 * Combine their visible material picker only if a complete set identifies one
 * output and one command source. Keep declaration and target-zone menus intact. */
export function materialConversion(entries: LanAction[], owner: PlayerSnapshot, index: Map<number, Material>) {
  const paid = entries.filter(a => a.kind === 'UseProgramSkill')
  if (!paid.length || entries.length < 2) return null
  const native = entries.filter(a => a.kind !== 'UseProgramSkill')
  const held = new Set([...owner.hand, ...owner.equipment, ...(owner.woodenOxGrain ?? [])].map(c => c.id))
  if (entries.some(a => !a.playedCardKind || a.targetCardId != null) ||
      paid.some(a => !a.minCards || a.minCards !== a.maxCards || !a.cardIds?.length ||
        a.fixedCardIds.length || a.fixedTargetSeats.length || a.selectedCardsSameNameOrAllEquipment ||
        a.selectableCardTargets || a.selectableCardGroupTargets || a.selectedCardCountMatchesTargets) ||
      native.some(a => a.fixedCardIds.length !== 1 || a.fixedTargetSeats.length > 1 ||
        a.maxCards || a.maxTargets || ['Recast','Snatch','Dismantlement','UseEquipmentEffect'].includes(a.kind))) return null

  const ids = unique(entries.flatMap(a => a.kind === 'UseProgramSkill' ? a.cardIds! : a.fixedCardIds))
  if (!ids.every(id => held.has(id) && index.get(id)?.seat === owner.seat)) return null
  const singles = new Map<number, LanAction[]>()
  for (const entry of native) {
    const id = entry.fixedCardIds[0]
    const modes = singles.get(id) ?? []
    if (modes.some(a => a.playedCardKind !== entry.playedCardKind ||
        a.fixedTargetSeats[0] === entry.fixedTargetSeats[0])) return null
    modes.push(entry)
    singles.set(id, modes)
  }
  for (const [i, a] of paid.entries()) {
    const sources = new Set(a.cardIds)
    if (a.minCards === 1 && a.cardIds!.some(id => singles.has(id))) return null
    if (paid.slice(0,i).some(b => b.minCards === a.minCards &&
      b.cardIds!.filter(id => sources.has(id)).length >= a.minCards)) return null
  }

  function accepts(a: LanAction, cards: number[]) {
    if (!validMaterials(a, cards, [], index, false)) return false
    // A printed suit can differ from the usable suit. Do not offer a first
    // card that has no possible partner under this particular activation.
    if (cards.length !== 1 || a.minCards !== 2 || !a.selectedCardsSameSuit) return true
    return a.cardIds!.some(id => id !== cards[0] && validMaterials(a, [cards[0],id], [], index, false))
  }
  function payment(cards: number[]) {
    return paid.find(a => cards.length === a.minCards && accepts(a, cards))
  }
  function fixed(cards: number[]) {
    return cards.length === 1 ? singles.get(cards[0]) ?? [] : []
  }
  const counts = paid.map(a => a.minCards)
  if (native.length) counts.push(1)
  const min = Math.min(...counts), max = Math.max(...counts)
  const count = min === max ? String(min) : min + '–' + max
  const sameSuit = paid.every(a => a.minCards === 1 || a.selectedCardsSameSuit) && max > 1
  return {
    prompt: (selected: number) => selected
      ? '已选 ' + selected + ' 张，请继续选择' + (sameSuit ? '同花色的牌' : '需要的牌')
      : sameSuit && min === 1 && max === 2 ? '请选择至多两张同花色的牌'
      : '请选择 ' + count + ' 张牌' + (sameSuit ? '，多张须同花色' : ''),
    payment, fixed,
    kind: (cards: number[]) => payment(cards)?.playedCardKind ?? fixed(cards)[0]?.playedCardKind,
    available: (cards: number[]) => ids.filter(id => cards.includes(id) ||
      (!cards.length && singles.has(id)) || paid.some(a => accepts(a, [...cards,id]))),
  }
}
