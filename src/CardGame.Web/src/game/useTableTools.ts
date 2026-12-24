import { useEffect, useState } from 'react'
import { appendPublicLog, movedIds, orderedHand, sortedIds } from './tableTools.ts'
import type { BattleCue, CardSnapshot } from './protocol.ts'

export type HandOrder = ReturnType<typeof useHandOrder>

export function useHandOrder(key:string, cards:CardSnapshot[]) {
  const [draft, set] = useState({key,ids:[] as number[]})
  const ordered = orderedHand(cards,draft.key === key ? draft.ids : [])
  useEffect(() => {
    if (draft.key !== key) { set({key,ids:[]}); return }
    if (!draft.ids.length) return
    const held = new Set(cards.map(c => c.id))
    const ids = draft.ids.filter(id => held.has(id))
    if (ids.length !== draft.ids.length) set({key,ids})
  },[key,cards,draft])
  return {
    cards: ordered,
    sort: (catalog:Parameters<typeof sortedIds>[1]) => set({key,ids:sortedIds(ordered,catalog)}),
    move: (from:number, to:number) => set({key,ids:movedIds(ordered,from,to)}),
  }
}

export function usePublicLog(key:string, fresh:BattleCue[]) {
  const [log, set] = useState({key,entries:fresh})
  useEffect(() => {
    set(current => {
      if (current.key !== key) return {key,entries:fresh}
      const entries = appendPublicLog(current.entries,fresh)
      return current.entries === entries ? current : {key,entries}
    })
  },[key,fresh])
  return log.key === key ? log.entries : fresh
}
