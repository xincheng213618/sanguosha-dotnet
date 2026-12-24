import { cardIndex } from '../art'
import type { CardSnapshot } from '../game/protocol'
import type { StartingCard } from './protocol'

const rankText = ['', 'A', '2', '3', '4', '5', '6', '7', '8', '9', '10', 'J', 'Q', 'K']

// Display identity within this list only. The card has not been dealt into a battle.
export function startingCard(card: StartingCard, id: number): CardSnapshot {
  return { ...card, id, rankText: rankText[card.rank] ?? '', displayName: cardIndex.get(card.kind)?.displayName ?? card.kind }
}
