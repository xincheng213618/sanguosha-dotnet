import type { Setup } from './protocol'
import sheet from './tactic-emblems.webp'

// These editions share an illustration, never a reward ID or a rule.
const shared = new Map([
  ['medicine', 'tactic-yaoli-current-2319'],
  ['supplies', 'tactic-economy-2090'],
  ['vitality', 'tactic-build-2054'],
  ['chapter-rest-maxhp', 'tactic-build-2054'],
  ['opening', 'tactic-build-2064'],
  ['draw', 'tactic-build-2059'],
  ['chapter-rest-draw', 'tactic-build-2059'],
  ['slash', 'tactic-lianji-current-2051'],
  ['tactic-jingyu-moulue-2-2026', 'tactic-build-2194'],
  ['tactic-duipai-2026', 'tactic-build-2201'],
])

export function iconId(setup: Setup, id: string) {
  const source = shared.get(id)
  return setup.icons[id] ?? setup.codex.find(item => item.runtimeId === id)?.icon ??
    (source ? setup.icons[source] : undefined)
}

const emblems = new Map([
  ['tactic-economy-2089', 'left top'],
  ['tactic-dantiaowang-current-2212', 'right top'],
  ['tactic-economy-2024', 'left bottom'],
  ['tactic-fenjin-current-2229', 'right bottom'],
])

export function drawnTactic(id: string, className = '') {
  const position = emblems.get(id)
  if (!position) return null
  return <span className={'sh-emblem' + (className ? ' ' + className : '')} aria-hidden="true"
    style={{ background: 'url(' + sheet + ') ' + position + ' / 200% 200% no-repeat', borderRadius: '50%' }}/>
}
