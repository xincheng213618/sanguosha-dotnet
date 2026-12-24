import { request } from './transport'
import { artKey, skins } from './art'
import type { BattleCue, GameSnapshot, GeneralSkill } from './game/protocol'
import type { Preferences } from './preferences'

export type Voice = { id:string; generalKey:string; skinId?:string | null; skinName:string; skillName:string;
  skillId?:string | null; role:'skill'|'death'; lineText?:string | null }
let voices: Promise<Voice[]> | undefined
export function allVoices() {
  return voices ??= request<Voice[]>('voices').catch(() => { voices = undefined; return [] })
}

// Resolve the same public owner and exact selected skin as the portrait. A missing
// binding is silence. A library preview never implies permission to auto-play it.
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
    const matches = list.filter(v => v.generalKey === key && v.skinId === selected &&
      (death ? v.role === 'death' : v.role === 'skill' && v.skillName === skill!.name))
    return matches.length ? matches[cue.sequence % matches.length] : undefined
  }
  if (player.isSecondaryGeneralPublic && player.secondaryGeneralId) {
    const secondary = resolve(player.secondaryGeneralId, player.secondarySkills)
    if (secondary) return secondary
  }
  if (player.isGeneralPublic) return resolve(player.generalId, player.skills)
}
export function voiceUrl(voice: Voice) { return '/api/voices/' + encodeURIComponent(voice.id) }
