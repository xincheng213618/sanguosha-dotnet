import type { CardSnapshot, LanAction, PlayerSnapshot, RoomView, Suit } from '../src/game/protocol.ts'

export function card(id: number, kind: string, suit: Suit = 'Spade'): CardSnapshot {
  return { id, kind, suit, rank: 9, rankText: '9', displayName: kind }
}

export function player(seat: number): PlayerSnapshot {
  return {
    seat, name: `席${seat}`, isHuman: true, role: seat ? null : 'Lord', isRoleRevealed: !seat,
    generalId: 'a', generalName: '甲', portraitKey: 'a', hp: 3, maxHp: 4, isAlive: true,
    isGeneralPublic: true, hasAlcoholEffect: false, isChained: false, handCount: 4,
    hand: seat ? [] : [card(1, 'Slash'), card(2, 'Dodge'), card(3, 'ThunderSlash', 'Club'), card(4, 'Crossbow', 'Diamond')],
    equipment: seat ? [card(7, 'Dilu')] : [card(5, 'BaguaFormation', 'Heart')], judgment: [],
  }
}

export function action(id: string, kind: string, fixedCardIds: number[] = [], fixedTargetSeats: number[] = [],
  extra: Partial<LanAction> = {}): LanAction {
  return { id, kind, label: '同名选项', fixedCardIds, fixedTargetSeats,
    minCards: 0, maxCards: 0, minTargets: 0, maxTargets: 0, cardIds: null, targetSeats: null, ...extra }
}

export function room(actions: LanAction[], kind = 'PlayCard'): RoomView {
  return {
    room: { id: 'table-a', name: '甲', modeId: 'identity:lan-5', modeName: '五人', capacity: 5, humans: 2, ai: 3, phase: 'Playing' },
    viewerSeat: 0, version: 10, isHost: true, actions, seats: [], messages: [], cues: [],
    game: {
      humanSeat: 0, status: 'AwaitingHumanPlay', winner: 'None', turnNumber: 4, currentSeat: 0,
      phase: 'Play', drawPileCount: 64, discardPileCount: 4, players: [player(0), player(1)],
      processingCardCount: 0, revision: 15, publicRevealedCards: [],
      pendingDecision: {
        kind, playerSeat: 0, prompt: '请选择', validCardIds: [], validTargetSeats: [], validContentIds: [],
        sourceSeat: null, incomingCard: null, promptId: { value: 11 }, revision: 15, requiredCardCount: 0,
        choices: [], targetSeat: null, requiredCardKind: null,
      },
    },
  }
}
