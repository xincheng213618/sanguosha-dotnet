import { useCallback, useRef, useState } from 'react'
import { artKey, requirePortraitIndex, skins } from './art'

export const operationDefaults = {
  autoTarget:true,
  smartResponse:false,
  doubleClickConfirm:true,
  showSkillHints:false,
}
export type OperationPreferences = typeof operationDefaults

export interface Preferences extends OperationPreferences {
  name: string
  avatar: string
  skins: Record<string, string>
  voiceSelections: Record<string, VoiceSelection>
  effects: boolean
  sounds: boolean
  volume: number
  musicVolume: number
  voiceVolume: number
  cardVolume: number
  effectVolume: number
  avoidVoiceOverlap: boolean
  battleTrack?: 'default' | 'local'
  voices: boolean
  music: boolean
  military: boolean
  count: 5 | 8
}

export interface VoiceSelection {
  // Missing groups follow the equipped skin. An explicitly empty group is muted.
  groups: Record<string, string[]>
  preferSkin: boolean
}

const key = 'card.profile'
const volume = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && value >= 0 && value <= 1
const object = (value: unknown): value is Record<string, unknown> => !!value && typeof value === 'object' && !Array.isArray(value)

function readSelections(value: unknown): Preferences['voiceSelections'] {
  if (!object(value)) return {}
  return Object.fromEntries(Object.entries(value).flatMap(([id, selection]) => {
    if (!object(selection) || !object(selection.groups)) return []
    const groups = Object.fromEntries(Object.entries(selection.groups).filter((entry): entry is [string, string[]] =>
      Array.isArray(entry[1]) && entry[1].every(v => typeof v === 'string')))
    return [[id, { groups, preferSkin: selection.preferSkin === true }]]
  }))
}

function read(): Preferences {
  let prefs: Partial<Preferences> = {}
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(key) || '{}')
    if (object(stored)) prefs = stored
  } catch { /* the current game remains playable without browser storage */ }
  return {
    name: (typeof prefs.name === 'string' && prefs.name.trim()) || '行云' + Math.floor(Math.random() * 900 + 100),
    avatar: typeof prefs.avatar === 'string' && prefs.avatar || 'classic:zhao-yun',
    skins: object(prefs.skins) ? Object.fromEntries(Object.entries(prefs.skins).filter(([,id]) => typeof id === 'string')) : {},
    voiceSelections: readSelections(prefs.voiceSelections),
    autoTarget: prefs.autoTarget !== false,
    smartResponse: prefs.smartResponse === true,
    doubleClickConfirm: prefs.doubleClickConfirm !== false,
    showSkillHints: prefs.showSkillHints === true,
    // Store the player's choice, never a transient OS accessibility setting.
    // Reduced motion affects rendering, not the saved default.
    effects: prefs.effects !== false,
    sounds: prefs.sounds === true,
    volume: volume(prefs.volume) ? prefs.volume : .4,
    musicVolume: volume(prefs.musicVolume) ? prefs.musicVolume : .28,
    voiceVolume: volume(prefs.voiceVolume) ? prefs.voiceVolume : 1,
    cardVolume: volume(prefs.cardVolume) ? prefs.cardVolume : 1,
    effectVolume: volume(prefs.effectVolume) ? prefs.effectVolume : 1,
    avoidVoiceOverlap: prefs.avoidVoiceOverlap !== false,
    battleTrack: prefs.battleTrack === 'default' ? 'default' : 'local',
    voices: prefs.voices !== false,
    music: prefs.music !== false,
    military: prefs.military !== false,
    count: prefs.count === 5 ? 5 : 8,
  }
}

// Desktop files contain presentation settings only. Validate everything before changing
// the profile, and never accept media paths or a replacement browser/room identity.
export async function desktopSettings(file: File) {
  if (file.size > 65536) throw new Error('设置文件不能超过 64 KB。')
  let data: unknown
  try { data = JSON.parse(await file.text()) } catch { throw new Error('无法读取设置，请选择 preferences.json。') }
  if (!object(data) || data.FormatVersion !== 1 || !volume(data.SoundVolume) ||
      typeof data.SoundEnabled !== 'boolean' || typeof data.MotionEnabled !== 'boolean' ||
      ('MusicEnabled' in data && typeof data.MusicEnabled !== 'boolean') ||
      ('VoiceEnabled' in data && typeof data.VoiceEnabled !== 'boolean'))
    throw new Error('设置格式或版本不匹配，原设置已保留。')
  const original = data.GeneralSkins ?? {}
  if (!object(original) || Object.keys(original).length > 512)
    throw new Error('皮肤设置格式不正确。')
  if (Object.keys(original).length) await requirePortraitIndex()
  const active = new Map<string, string>()
  let ignored = 0
  for (const [id, skin] of Object.entries(original)) {
    if (!id || id.length > 100 || typeof skin !== 'string' || !skin.trim() || skin.length > 100)
      throw new Error('皮肤设置格式不正确。')
    if (skins(id).some(option => option.id === skin)) active.set(artKey(id), skin)
    else ignored++
  }
  const changes = {
    effects: data.MotionEnabled, sounds: data.SoundEnabled, volume: data.SoundVolume,
    music: data.MusicEnabled !== false, voices: data.VoiceEnabled !== false, skins: Object.fromEntries(active),
  }
  return { changes, ignored }
}

export function usePreferences() {
  const [prefs, set] = useState(read)
  const latest = useRef(prefs)
  const [unsaved, flag] = useState(false)
  const update = useCallback((changes: Partial<Preferences>) => {
    const next = { ...latest.current, ...changes }
    latest.current = next
    set(next)
    try { localStorage.setItem(key, JSON.stringify(next)); flag(false) } catch { flag(true) }
  }, [])
  return { prefs, update, unsaved }
}
export type Profile = ReturnType<typeof usePreferences>
