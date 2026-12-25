import { request } from './transport'
import { artKey, skins } from './art'
import type { BattleCue, GameSnapshot, GeneralSkill } from './game/protocol'
import type { Preferences, VoiceSelection } from './preferences'

export type Voice = { id:string; generalId?:string | null; generalKey:string; skinId?:string | null; skinName:string; skillName:string;
  skillId?:string | null; role:'skill'|'death'; lineText?:string | null }
let voices: Promise<Voice[]> | undefined
export function allVoices() {
  return voices ??= request<Voice[]>('voices').catch(() => { voices = undefined; return [] })
}

// Some editions share portrait files without sharing a voice performance.
export function voicesForGeneral(list: Voice[], id: string) {
  const key = artKey(id)
  return list.filter(v => v.generalId ? v.generalId === id : v.generalKey === key)
}

export function voiceGroup(v: Voice) {
  return v.role === 'death' ? 'death' : 'skill:' + v.skillName
}

// Only an explicit, saved selection may override the skin. An audition, a
// highlighted portrait or a saved ID for another skill is never a match.
export function selectedLines(group: Voice[], skin: string | undefined, selection?: VoiceSelection) {
  if (!group.length) return []
  const chosen = selection?.groups[voiceGroup(group[0])]
  const current = group.filter(v => !!skin && v.skinId === skin)
  if (!chosen) return current
  const enabled = group.filter(v => chosen.includes(v.id))
  if (selection?.preferSkin && enabled.some(v => v.skinId === skin && skin))
    return enabled.filter(v => v.skinId === skin)
  return enabled
}

export function voiceFor(list: Voice[], cue: BattleCue, game: GameSnapshot, prefs: Preferences): Voice | undefined {
  const death = cue.kind === 'Death'
  if (!death && (cue.kind !== 'Skill' || !cue.skillId)) return
  const seat = death ? cue.targetSeats[0] ?? cue.sourceSeat : cue.sourceSeat
  const player = game.players.find(p => p.seat === seat)
  if (!player || (death && (player.isResting || cue.label.replace(/\s/g,'') === '休整'))) return
  const resolve = (id: string, skills: GeneralSkill[] = []) => {
    const skill = death ? undefined : skills.find(s => (s.contentId ?? s.id) === cue.skillId)
    if (!death && !skill) return
    const key = artKey(id)
    const options = skins(id)
    const selected = prefs.skins[id] ?? prefs.skins[key] ?? options[0]?.id
    if (!selected || !options.some(skin => skin.id === selected)) return
    const group = voicesForGeneral(list, id).filter(v =>
      death ? v.role === 'death' : v.role === 'skill' && v.skillName === skill!.name &&
        (!v.skillId || v.skillId === cue.skillId))
    const matches = selectedLines(group, selected, prefs.voiceSelections?.[id])
    return matches.length ? matches[cue.sequence % matches.length] : undefined
  }
  if (player.isSecondaryGeneralPublic && player.secondaryGeneralId) {
    const secondary = resolve(player.secondaryGeneralId, player.secondarySkills)
    if (secondary) return secondary
  }
  if (player.isGeneralPublic) return resolve(player.generalId, player.skills)
}
export function voiceUrl(voice: Voice) { return '/api/voices/' + encodeURIComponent(voice.id) }
