import { useState } from 'react'

export interface Preferences {
  name: string
  avatar: string
  skins: Record<string, string>
  speed: number
  effects: boolean
  sounds: boolean
  military: boolean
  count: 5 | 8
}

const key = 'card.profile'
function read(): Preferences {
  let prefs: Partial<Preferences> = {}
  try { prefs = JSON.parse(localStorage.getItem(key) || '{}') || {} } catch { /* use defaults */ }
  return {
    name: (typeof prefs.name === 'string' && prefs.name.trim()) || '行云' + Math.floor(Math.random() * 900 + 100),
    avatar: prefs.avatar || 'classic:zhao-yun',
    skins: prefs.skins ?? {},
    speed: [0.7, 1, 2].includes(Number(prefs.speed)) ? Number(prefs.speed) : 1,
    effects: prefs.effects ?? !matchMedia('(prefers-reduced-motion: reduce)').matches,
    sounds: prefs.sounds === true,
    military: prefs.military ?? true,
    count: prefs.count === 5 ? 5 : 8,
  }
}
export function usePreferences() {
  const [prefs, set] = useState(read)
  function update(changes: Partial<Preferences>) {
    const next = { ...prefs, ...changes }
    set(next)
    try { localStorage.setItem(key, JSON.stringify(next)) } catch { /* only this session */ }
  }
  return { prefs, update }
}
export type Profile = ReturnType<typeof usePreferences>
