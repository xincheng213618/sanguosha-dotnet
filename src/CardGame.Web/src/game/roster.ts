import type { GeneralChoice, LanAction, PromptChoice } from './protocol'

export type GeneralOffer = LanAction & { general:GeneralChoice }
export type Candidate = { family:string; action:GeneralOffer; versions:GeneralOffer[] }

// Only the engine can establish that two editions share one offered slot.
// A shared picture, name or character key is not enough to merge their actions.
export function rosterChoices(offers:GeneralOffer[], choices:PromptChoice[],
  previews:ReadonlyMap<string,string>, faction:string, edition:string, search:string) {
  const families = new Map<string,string>()
  const health = new Map<string,string>()
  for (const {parameters:p} of choices) {
    if (!p?.['general-id']) continue
    const id=p['general-id']
    if (p['candidate-general-id']) families.set(id,p['candidate-general-id'])
    if (p['health-preview']) health.set(id,p['health-preview'])
  }
  const query = search.trim().toLowerCase()
  const candidates = new Map<string,Candidate>()
  for (const action of offers) {
    const g = action.general
    if (faction && g.factionId !== faction || edition && g.rosterCategory !== edition) continue
    if (query && !g.name.toLowerCase().includes(query) && !g.variant?.toLowerCase().includes(query) &&
      !g.skills.some(s=>s.name.toLowerCase().includes(query) || s.description?.toLowerCase().includes(query))) continue
    const family=families.get(g.id) ?? g.id
    const candidate=candidates.get(family)
    if (!candidate) candidates.set(family,{ family, action, versions:[action] })
    else {
      candidate.versions.push(action)
      const selected=previews.get(family)
      if (selected === g.id || (g.id===family && candidate.action.general.id!==selected)) candidate.action=action
    }
  }
  return { list:[...candidates.values()], families, health }
}
