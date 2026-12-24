import type { CardSnapshot, GameSnapshot, LanAction, PlayerSnapshot } from './protocol.ts'
import { displaySeat } from './board.ts'

export interface Material {
  id: number
  zone: 'Hand' | 'Equipment' | 'Judgment' | 'Public' | 'Private' | 'Deck' | 'Other'
  seat: number | null
  card: CardSnapshot | null
  label: string
}

export const suits = { Heart: '♥', Diamond: '♦', Spade: '♠', Club: '♣', None: '' }
export const cardPip = (card: CardSnapshot) => suits[card.suit] + card.rankText

export interface CardPile {
  name: string
  count: number
  cards: CardSnapshot[]
  private: boolean
  recorded?: Record<number, string>
}

/** Count-only piles stay count-only in both the inspector and the picker. */
export function playerPiles(player: PlayerSnapshot, viewer: number): CardPile[] {
  const own = viewer === player.seat
  const piles: CardPile[] = []
  function add(name: string, faces?: CardSnapshot[], count?: number, hidden = false) {
    const cards = hidden && !own ? [] : faces ?? []
    const size = count ?? cards.length
    if (size) piles.push({ name, count: size, cards, private: hidden })
  }
  add('木牛流马', player.woodenOxGrain, player.woodenOxGrainCount, true)
  const stars = [...(player.skills ?? []),...(player.secondarySkills ?? [])].some(s => s.id?.endsWith(':qixing'))
  add(stars ? '星' : '私有牌', player.privateReserveCards, player.privateReserveCount, true)
  add(player.authorityName ?? '武将牌', player.authorityCards, player.authorityCount)
  add('创', player.buquWounds)
  add('醇', player.chunlaoCards, player.chunlaoCount)
  add('破军', player.pojunHoldCards, player.pojunHoldCount)
  add(player.publicDeferredPileName || '暂存', player.publicDeferredPileCards, player.publicDeferredPileCount)
  for (const curse of player.sourceCurses ?? []) add('咒', [curse.card])
  if (player.publicPersistentPiles?.length) {
    for (const pile of player.publicPersistentPiles) add(pile.name || '武将牌', pile.cards, pile.count)
  } else add(player.publicPersistentPileName || '武将牌', player.publicPersistentPileCards, player.publicPersistentPileCount)
  for (const pile of player.namedAmbushPiles ?? []) {
    if (!pile.count) continue
    const entries = own ? pile.entries ?? [] : []
    piles.push({name: pile.pileName, count: pile.count, cards: entries.map(e => e.card), private: true,
      recorded: own ? Object.fromEntries(entries.map(e => [e.card.id, e.recordedKind])) : undefined})
  }
  for (const pile of player.privateWhirlPiles ?? []) add(pile.pileName, pile.cards, pile.count, true)
  for (const pile of player.privateTurnHolds ?? []) add('暂扣', pile.cards, pile.count, true)
  add('本轮暂扣', undefined, player.roundHoldCount, true)
  return piles
}

/** Only index faces actually supplied to this viewer. Never assign IDs to a hidden hand. */
export function materialIndex(game: GameSnapshot | null, viewer: number) {
  const entries = new Map<number, Material>()
  if (!game) return entries
  const order = game.tableOrder
  function add(cards: CardSnapshot[] | undefined, zone: Material['zone'], area: string, seat: number | null = null) {
    for (const card of cards ?? []) {
      if (card.id <= 0 || entries.has(card.id)) continue
      const owner = seat !== null && seat !== viewer ? `${displaySeat(seat, order)}号` : ''
      const face = `${cardPip(card)} ${card.displayName}`.trim()
      entries.set(card.id, { id: card.id, card, zone, seat, label: `${owner}${area} · ${face}` })
    }
  }
  for (const player of game.players) {
    if (player.seat === viewer) {
      add(player.hand, 'Hand', '手牌', viewer)
    } else if (player.viewerCanUseHand) {
      add(player.hand, 'Other', '手牌', player.seat)
    } else {
      add(player.hand.filter(card => card.publicHandOwnerSeat === player.seat), 'Public', '明牌', player.seat)
    }
    add(player.equipment, 'Equipment', '装备', player.seat)
    add(player.judgment, 'Judgment', '判定', player.seat)
    for (const pile of playerPiles(player, viewer))
      add(pile.cards, pile.private ? 'Private' : 'Public', pile.name, player.seat)
  }
  add(game.benevolenceCards, 'Public', '仁区')
  add(game.publicRevealedCards, 'Public', '亮出')
  add(game.pendingDecision?.deckReorder?.cards, 'Deck', '牌堆')
  add(game.privateRevealedCards, 'Private', '查看')
  return entries
}

export const containsAll = (ids: number[], selected: number[]) => selected.every(id => ids.includes(id))
export const startsWith = (ids: number[], selected: number[]) => selected.every((id, i) => ids[i] === id)
export const unique = (ids: number[]) => [...new Set(ids)]

function validFaces(action: LanAction, cards: number[], index: Map<number, Material>, complete: boolean) {
  if (!action.selectedCardsSameSuit && !action.selectedCardsDistinctSuits &&
      !action.selectedCardsSameNameOrAllEquipment) return true
  const faces = cards.map(id => index.get(id)?.card).filter((face): face is CardSnapshot => !!face)
  if (faces.length !== cards.length) return false
  if (action.selectedCardsSameSuit) {
    const suits = faces.map(card => action.selectableCardSuitOverrides?.[card.id] ?? card.suit)
    if (new Set(suits).size > 1) return false
  }
  if (action.selectedCardsDistinctSuits && new Set(faces.map(card => card.suit)).size !== cards.length)
    return false
  if (action.selectedCardsSameNameOrAllEquipment) {
    if (complete && cards.length < 2) return false
    const slashes = ['Slash', 'FireSlash', 'ThunderSlash', 'ColdSlash']
    const names = faces.map(card => slashes.includes(card.kind) ? 'Slash' : card.kind)
    if (new Set(names).size > 1 && !containsAll(action.selectableEquipmentCardIds ?? [], cards)) return false
  }
  return true
}

/**
 * Additional user selections are a draft of one published skill, equipment or
 * discard action. Preserve any constraints between the two lists. During a
 * partial pick allow prefixes; final approval requires a complete match.
 */
export function validMaterials(
  action: LanAction, cards: number[], targets: number[], index: Map<number, Material>, complete: boolean,
) {
  if (cards.length > action.maxCards || targets.length > action.maxTargets ||
      new Set(cards).size !== cards.length || new Set(targets).size !== targets.length ||
      !containsAll(action.cardIds ?? [], cards) || !containsAll(action.targetSeats ?? [], targets)) return false
  if (complete && (cards.length < action.minCards || targets.length < action.minTargets)) return false
  if (action.selectedCardCountMatchesTargets &&
      (complete ? cards.length !== targets.length : cards.length > action.maxTargets || targets.length > action.maxCards))
    return false
  if (!validFaces(action, cards, index, complete)) return false

  if (action.selectableCardTargets) {
    if (cards.length > 1 || targets.length > 1 || (complete && (!cards.length || !targets.length))) return false
    if (!action.selectableCardTargets.some(pair =>
      (!cards.length || cards[0] === pair.cardId) && (!targets.length || targets[0] === pair.targetSeat))) return false
  }
  if (action.selectableTargetSequences && !action.selectableTargetSequences.some(seq =>
    startsWith(seq, targets) && (!complete || targets.length === seq.length))) return false
  if (action.selectableCardGroupTargets) {
    // A single group of physical cards must support all targets, even if
    // different partial material groups would each support one of them.
    const groups = action.selectableCardGroupTargets.filter(group =>
      containsAll(group.cardIds, cards) && (!complete || group.cardIds.length === cards.length))
    if (!groups.some(candidate => targets.every(target => groups.some(group =>
      group.targetSeat === target && group.cardIds.length === candidate.cardIds.length &&
      containsAll(group.cardIds, candidate.cardIds))))) return false
  }
  return true
}
