import type { BattleCue, RoomView } from './game/protocol'

export const priority = {
  victory: 100, defeat: 100, draw: 100, death: 90, dying: 90, yourturn: 80, prompt: 80, hit: 60,
  fire: 60, thunder: 60, recover: 50, stoneaxe: 40, qinglong: 40, response: 30, card: 10,
}
export type Sound = keyof typeof priority
export type Notice = 'victory' | 'defeat' | 'draw' | 'yourturn' | 'prompt'

export function soundFor(cue: BattleCue): Sound | undefined {
  switch (cue.kind) {
    case 'Card': case 'Judgment': case 'Draw': return 'card'
    case 'Response': case 'Skill': return 'response'
    case 'Damage': return cue.nature === 'Fire' ? 'fire' : cue.nature === 'Thunder' ? 'thunder' : 'hit'
    case 'HpLoss': return 'hit'
    case 'Recovery': return 'recover'
    case 'Death': return 'death'
    case 'Dying': return 'dying'
    case 'Weapon':
      if (cue.cardKind === 'StoneAxe') return 'stoneaxe'
      if (cue.cardKind === 'QinglongCrescentBlade') return 'qinglong'
  }
}

export function soundNotice(previous: RoomView, view: RoomView): Notice | undefined {
  const game = view.game
  if (!game || previous.room.id !== view.room.id) return
  if (game.status === 'Completed') {
    if (previous.game?.status === 'Completed') return
    const outcome = view.summary?.outcome
    if (outcome) return outcome === 'Win' ? 'victory' : outcome === 'Loss' ? 'defeat' : 'draw'
    const me = game.players.find(p => p.seat === view.viewerSeat)
    if (!me || game.winner === 'Draw' || game.winner === 'None') return 'draw'
    const won = game.winnerTeamId ? me.teamId === game.winnerTeamId :
      game.winnerSeat != null ? game.winnerSeat === me.seat :
      game.winnerFactionId ? me.factionId === game.winnerFactionId :
      game.winner === 'LordAndLoyalists' ? me.role === 'Lord' || me.role === 'Loyalist' :
      game.winner === 'Rebels' ? me.role === 'Rebel' : game.winner === me.role
    return won ? 'victory' : 'defeat'
  }
  const prompt = game.pendingDecision
  if (prompt?.playerSeat === view.viewerSeat && prompt.promptId.value !== previous.game?.pendingDecision?.promptId.value)
    return prompt.kind === 'PlayCard' ? 'yourturn' : 'prompt'
}
