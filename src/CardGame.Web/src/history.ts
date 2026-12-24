export interface PlayerResult {
  seat: number
  generalName: string
  secondaryGeneralName?: string | null
  camp: string
  isHuman: boolean
  isAlive: boolean
  isResting?: boolean
  cardsUsed: number
  responses: number
  damageDealt: number
  damageTaken: number
  recovery: number
  rescueCards: number
  defeats: number
  displaySeatNumber?: number | null
  survivalRank?: number | null
  teamRank?: number | null
  teamTreasures?: number | null
}
export interface HistoryEntry {
  formatVersion: number
  id: string
  mode: string
  recordedAtUtc: string
  outcome: 'Win' | 'Loss' | 'Draw'
  summary: {
    turnCount: number
    players: PlayerResult[]
    isSurvival?: boolean
    dragonBoatRounds?: number | null
    dragonBoatTeams?: {teamId:string; rank:number; treasures:number; reachedSequence?:number; tangZiVictory?:boolean}[] | null
  }
}

const results = ['Win','Loss','Draw'] as const
const numeric = (value: unknown, limit = 1e9) =>
  typeof value === 'number' && Number.isSafeInteger(value) && value >= 0 && value <= limit
const name = (value: unknown) => typeof value === 'string' && value.trim().length && value.length <= 80
const counts = ['cardsUsed','responses','damageDealt','damageTaken','recovery','rescueCards','defeats'] as const

// Only reconstruct public fields. Old desktop archives use PascalCase and numeric outcomes.
export function parseHistory(input: unknown): HistoryEntry | null {
  if (!input || typeof input !== 'object') return null
  const read = (value: object) => Object.fromEntries(Object.entries(value).map(([key, item]) =>
    [key.charAt(0).toLowerCase() + key.slice(1), item]))
  const data = read(input)
  const outcome = typeof data.outcome === 'number' ? results[data.outcome] : data.outcome
  if (data.formatVersion !== 1 || typeof data.id !== 'string' || !/^[0-9a-f]{64}$/i.test(data.id) ||
    !name(data.mode) || !results.includes(outcome) || typeof data.recordedAtUtc !== 'string' ||
    !Number.isFinite(Date.parse(data.recordedAtUtc)) || !data.summary) return null
  const summary = read(data.summary)
  if (!numeric(summary.turnCount) || !Array.isArray(summary.players) ||
    !summary.players.length || summary.players.length > 16) return null
  const players: PlayerResult[] = []
  for (const row of summary.players) {
    if (!row || typeof row !== 'object') return null
    const p = read(row)
    if (!numeric(p.seat, 15) || players.some(q => q.seat === p.seat) || !name(p.generalName) ||
      (p.secondaryGeneralName != null && !name(p.secondaryGeneralName)) || !name(p.camp) ||
      p.camp.length > 30 || typeof p.isHuman !== 'boolean' || typeof p.isAlive !== 'boolean' || counts.some(k => !numeric(p[k])) ||
      [p.survivalRank,p.displaySeatNumber,p.teamRank].some(n => n != null && (!numeric(n, summary.players.length) || n < 1)) ||
      (p.teamTreasures != null && !numeric(p.teamTreasures, 12))) return null
    players.push({seat:p.seat, generalName:p.generalName, secondaryGeneralName:p.secondaryGeneralName,
      camp:p.camp, isHuman:p.isHuman, isAlive:p.isAlive, isResting:p.isResting === true, cardsUsed:p.cardsUsed,
      responses:p.responses, damageDealt:p.damageDealt, damageTaken:p.damageTaken, recovery:p.recovery,
      rescueCards:p.rescueCards, defeats:p.defeats, displaySeatNumber:p.displaySeatNumber, survivalRank:p.survivalRank,
      teamRank:p.teamRank, teamTreasures:p.teamTreasures})
  }
  if (players.filter(p => p.isHuman).length !== 1) return null
  const ranks = players.flatMap(p => p.survivalRank == null ? [] : [p.survivalRank])
  if (new Set(ranks).size !== ranks.length) return null
  const normalized: HistoryEntry['summary'] = { turnCount:summary.turnCount, players, isSurvival:summary.isSurvival === true }
  if (summary.dragonBoatTeams != null) {
    if (players.length !== 8 || !Array.isArray(summary.dragonBoatTeams) || summary.dragonBoatTeams.length !== 4 ||
      ![1,2].includes(summary.dragonBoatRounds) || ranks.length || normalized.isSurvival) return null
    const teams: NonNullable<HistoryEntry['summary']['dragonBoatTeams']> = []
    for (const row of summary.dragonBoatTeams) {
      if (!row || typeof row !== 'object') return null
      const t = read(row)
      if (!['team:wei','team:shu','team:wu','team:qun'].includes(t.teamId) || !numeric(t.rank,4) || !t.rank ||
        !numeric(t.treasures,12) || (t.reachedSequence!=null && !numeric(t.reachedSequence)) ||
        teams.some(team => team.teamId === t.teamId || team.rank === t.rank) ||
        players.filter(p => p.teamRank === t.rank && p.teamTreasures === t.treasures).length !== 2) return null
      teams.push({teamId:t.teamId, rank:t.rank, treasures:t.treasures, reachedSequence:t.reachedSequence,
        tangZiVictory:t.tangZiVictory === true})
    }
    normalized.dragonBoatRounds = summary.dragonBoatRounds
    normalized.dragonBoatTeams = teams
  } else if (players.some(p => p.teamRank != null || p.teamTreasures != null) || summary.dragonBoatRounds != null) return null
  return { formatVersion:1, id:data.id.toLowerCase(), mode:data.mode, outcome, summary:normalized,
    recordedAtUtc:new Date(data.recordedAtUtc).toISOString() }
}

let database: Promise<IDBDatabase> | undefined
const pending = new Map<string, HistoryEntry>()
function openHistory() {
  return database ??= new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open('card.history', 1)
    request.onupgradeneeded = () => {
      request.result.createObjectStore('results', {keyPath:'id'}).createIndex('time','recordedAtUtc')
    }
    request.onerror = () => reject(request.error)
    request.onsuccess = () => resolve(request.result)
  })
}

export async function rememberMatch(entry: HistoryEntry): Promise<boolean> {
  const match = parseHistory(entry)
  if (!match) return false
  if (pending.has(match.id)) return false
  pending.set(match.id, match)
  try {
    const db = await openHistory()
    const inserted = await new Promise<boolean>((resolve, reject) => {
      const tx = db.transaction('results', 'readwrite')
      const store = tx.objectStore('results')
      const check = store.getKey(match.id)
      check.onsuccess = () => { if (!check.result) store.add(match) }
      tx.oncomplete = () => resolve(!check.result)
      tx.onabort = () => reject(tx.error)
    })
    pending.delete(match.id)
    return inserted
  } catch { return true } // Available for this tab's list and export even if the browser blocked IndexedDB.
}

export async function readHistory(all = false) {
  const records = new Map(pending)
  let temporary = records.size > 0
  try {
    const db = await openHistory()
    await new Promise<void>((resolve, reject) => {
      let persisted = 0
      const cursor = db.transaction('results').objectStore('results').index('time').openCursor(null, 'prev')
      cursor.onerror = () => reject(cursor.error)
      cursor.onsuccess = () => {
        const item = cursor.result
        if (!item || (!all && persisted >= 50)) { resolve(); return }
        const match = parseHistory(item.value)
        if (match) { records.set(match.id,match);persisted++ }
        item.continue()
      }
    })
  } catch { temporary = true }
  const list = [...records.values()].sort((a,b) => b.recordedAtUtc.localeCompare(a.recordedAtUtc))
  return { list: all ? list : list.slice(0,50), temporary }
}

export function saveJson(name: string, value: unknown) {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob([JSON.stringify(value, null, 2)], { type: 'application/json' }))
  link.download = name
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 30000)
}
