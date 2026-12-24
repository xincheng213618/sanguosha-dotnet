import type { GameSnapshot, GeneralSkill, PlayerSnapshot, RoomSummary } from './protocol.ts'

export const factions: Record<string, string> = {
  wei: '魏', shu: '蜀', wu: '吴', qun: '群', god: '神', jin: '晋', ye: '野心家', ambitious: '野心家',
}
const teams: Record<string, string> = {
  'team:shanhe-player': '义军', 'team:shanhe-enemy': '敌军', 'team:cao': '曹操军', 'team:yuan': '袁绍军',
  'team:wei': '魏军', 'team:shu': '蜀军', 'team:wu': '吴军', 'team:qun': '群雄',
  'team:allies': '联合军', 'team:boss': '敌军', 'team:beasts': '凶兽', 'team:nian': '年兽',
  'team:hell': '阎罗', 'team:blue': '青队', 'team:red': '赤队',
}
const roles: Record<string, string> = {
  Lord: '主公', Loyalist: '忠臣', Rebel: '反贼', Renegade: '内奸', TeamA: '甲队', TeamB: '乙队', Contestant: '参战者',
}
const winners: Record<string, string> = {
  LordAndLoyalists: '主忠获胜', Rebels: '反贼获胜', Renegade: '内奸获胜', Draw: '平局',
  TeamA: '甲队获胜', TeamB: '乙队获胜', RankedTeams: '竞分结束', SoleSurvivor: '决出胜者',
}

// Presentation order can rotate, while commands and animation anchors use the
// original seat. Keep this conversion out of the decision model.
export function displaySeat(seat: number, order?: readonly number[]) {
  const index = order?.indexOf(seat) ?? -1
  return (index < 0 ? seat : index) + 1
}

export function orderedPlayers(game: GameSnapshot) {
  return game.tableOrder
    ? [...game.players].sort((a, b) => displaySeat(a.seat, game.tableOrder) - displaySeat(b.seat, game.tableOrder))
    : game.players
}

const slotNames: Record<string, string> = {
  Weapon: '武器', Armor: '防具', OffensiveHorse: '进攻坐骑', DefensiveHorse: '防御坐骑', Treasure: '宝物',
}

export function equipmentChanges(p: PlayerSnapshot) {
  if (p.isEquipmentAreaAbolished) return ['装备区已废除']
  return Object.entries(p.equipmentSlotCapacities ?? {}).flatMap(([slot, count]) => {
    const name = slotNames[slot]
    if (!name || count === 1) return []
    return [count === 0 ? name + '栏已废除' : name + '栏 × ' + count]
  })
}

export function factionName(id?: string | null) {
  return id ? factions[id] ?? id : ''
}

export function teamName(id: string, game?: GameSnapshot, room?: RoomSummary) {
  if (game?.wushuang) {
    const { seat } = game.wushuang
    const own = game.players.find(p => p.seat === seat)?.teamId
    if (own && game.players.some(p => p.teamId === id)) return id === own ? '己方' : '对手'
  }
  if (game?.dragonBoatStandings && id.startsWith('team:')) return factionName(id.slice(5)) + '船'
  return room?.teamNames?.[id] ?? teams[id] ?? id
}

export function affiliation(p: PlayerSnapshot, viewer: number, game?: GameSnapshot, room?: RoomSummary) {
  const self = viewer === p.seat
  if (p.identityConcealed && !self) return ''
  if (game?.wushuang) return self ? '己方' : '对手'
  if (game?.modeKind === 'NationalWarLite')
    return self || p.isFactionRevealed ? factionName(p.factionId) : ''
  if (p.teamId && (self || p.isTeamRevealed || game?.modeKind === 'Team')) return teamName(p.teamId, game, room)
  if (p.survivalRank != null) return '第' + p.survivalRank + '名'
  return p.role && (self || p.isRoleRevealed || p.role === 'Lord') ? roles[p.role] ?? '' : ''
}

export function victory(game: GameSnapshot, room: RoomSummary) {
  if (game.winner === 'Draw') return winners.Draw
  if (game.wushuang) {
    const { seat } = game.wushuang
    const self = game.players.find(p => p.seat === seat)
    const won = self && (game.winnerTeamId && self.teamId ? game.winnerTeamId === self.teamId
      : game.winnerSeat != null ? game.winnerSeat === self.seat
      : (game.winner === 'TeamA' || game.winner === 'TeamB') && self.role ? self.role === game.winner : undefined)
    if (won != null) return won ? '己方获胜' : '对手获胜'
  }
  if (game.winnerSeat != null && game.winner === 'SoleSurvivor') {
    const p = game.players.find(player => player.seat === game.winnerSeat)
    return (p?.generalName || displaySeat(game.winnerSeat, game.tableOrder) + '号位') + '获胜'
  }
  if (game.winnerTeamId) return teamName(game.winnerTeamId, game, room) + (game.winner === 'RankedTeams' ? '夺魁' : '获胜')
  if (game.winnerFactionId) return factionName(game.winnerFactionId) + '势力获胜'
  return winners[game.winner] ?? '本局结束'
}

export interface KnownGeneral {
  id: string
  name: string
  portraitKey?: string
  skills: GeneralSkill[]
  revealed: boolean
}

// A hidden general is known to its owner only. A placeholder in the public
// projection must never be used to request a portrait or display private skills.
export function generals(p: PlayerSnapshot, viewer: number) {
  const self = p.seat === viewer
  const primary: KnownGeneral | null = p.isGeneralPublic || (self && p.skills != null)
    ? { id: p.generalId, name: p.generalName, portraitKey: p.portraitKey, skills: p.skills ?? [], revealed: p.isGeneralPublic } : null
  const secondary: KnownGeneral | null = p.secondaryGeneralId && (p.isSecondaryGeneralPublic || self)
    ? { id: p.secondaryGeneralId, name: p.secondaryGeneralName ?? '副将', portraitKey: p.secondaryPortraitKey, skills: p.secondarySkills ?? [],
      revealed: !!p.isSecondaryGeneralPublic } : null
  return { primary, secondary }
}

export function seatTitle(p: PlayerSnapshot, viewer: number, order?: readonly number[]) {
  const { primary, secondary } = generals(p, viewer)
  return [primary?.name, secondary?.name].filter(Boolean).join(' / ') || displaySeat(p.seat, order) + '号位'
}

// Rotate clockwise from the viewer's lower right. The crown runs right to left.
export function seatPosition(total: number, offset: number) {
  const rail = total <= 4 ? 0 : total <= 6 ? 1 : total <= 10 ? 2 : 3
  const top = total - 1 - 2 * rail
  if (offset <= rail || offset >= total - rail) {
    const right = offset <= rail
    return { className: right ? 'rail right' : 'rail left', index: right ? rail - offset : offset - total + rail, count: rail }
  }
  return { className: 'crown', index: top - (offset - rail), count: top }
}
