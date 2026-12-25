import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react'
import type { Profile } from './preferences'
import { request } from './transport'

export type AudioScene = 'lobby' | 'battle'
const dbName = 'card.local-audio'
const storeName = 'tracks'
const changed = 'card-track-changed'
const sceneChanged = 'card-scene-changed'

// Only scene names are used in playback URLs. A catalogue entry is a display
// label, never an address or path received from a user or a settings file.
type Library = Partial<Record<AudioScene, string>>
let library: Promise<Library> | undefined
export function sceneMusic(): Promise<Library> {
  return library ??= request<Library>('music').catch(() => {
    library = undefined
    return {}
  })
}

// A custom file stays in this origin's IndexedDB even while the default track is selected.
async function access(scene: AudioScene, replacement?: File | null) {
  const db = await new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(dbName, 1)
    request.onupgradeneeded = () => request.result.createObjectStore(storeName)
    request.onsuccess = () => resolve(request.result)
    request.onerror = () => reject(request.error)
    request.onblocked = () => reject(new Error('请先关闭其他正在使用音乐库的页面。'))
  })
  try {
    return await new Promise<File | undefined>((resolve, reject) => {
      const transaction = db.transaction(storeName, replacement === undefined ? 'readonly' : 'readwrite')
      const store = transaction.objectStore(storeName)
      const request = replacement === undefined ? store.get(scene) :
        replacement === null ? store.delete(scene) : store.put(replacement, scene)
      transaction.oncomplete = () => resolve(request.result instanceof File ? request.result : undefined)
      transaction.onabort = () => reject(transaction.error)
    })
  } finally { db.close() }
}

export const localTrack = (scene: AudioScene) => access(scene)

async function validate(file: File) {
  const url = URL.createObjectURL(file)
  const test = new Audio()
  try {
    await new Promise<void>((resolve, reject) => {
      const fail = () => reject(new Error('浏览器无法读取这份音频，请更换本地文件。'))
      const timer = setTimeout(fail, 12000)
      test.preload = 'metadata'
      test.onloadedmetadata = () => {
        clearTimeout(timer)
        if (Number.isFinite(test.duration) && test.duration > 0) resolve()
        else fail()
      }
      test.onerror = () => { clearTimeout(timer); fail() }
      test.src = url
    })
  } finally {
    test.onerror = test.onloadedmetadata = null
    test.removeAttribute('src')
    test.load()
    URL.revokeObjectURL(url)
  }
}

export async function setLocalTrack(scene: AudioScene, file: File | null) {
  if (file) await validate(file)
  try { await access(scene, file) } catch {
    throw new Error('本地音频未能保存，请检查浏览器存储权限和可用空间。')
  }
  window.dispatchEvent(new CustomEvent(changed, { detail: scene }))
}

// Scene ownership follows the mounted table, including an expedition, tutorial or
// practice board. A completed battle owns a silent scene until the player leaves.
const boards = new Map<symbol, boolean>()
function listen(callback: () => void) {
  window.addEventListener(sceneChanged, callback)
  return () => window.removeEventListener(sceneChanged, callback)
}
function sceneSnapshot(): AudioScene | null {
  if (!boards.size) return 'lobby'
  return Array.from(boards.values()).every(Boolean) ? null : 'battle'
}
export function useBattleScene(finished: boolean) {
  useLayoutEffect(() => {
    const id = Symbol()
    boards.set(id, finished)
    window.dispatchEvent(new Event(sceneChanged))
    return () => {
      boards.delete(id)
      window.dispatchEvent(new Event(sceneChanged))
    }
  }, [finished])
}

export function useBackgroundAudio({ prefs, update }: Profile) {
  const scene = useSyncExternalStore(listen, sceneSnapshot)
  const [revision, refresh] = useState(0)
  const level = prefs.volume * prefs.musicVolume
  const enabled = prefs.sounds && prefs.music && level > 0
  const useDefault = scene === 'battle' && prefs.battleTrack === 'default'
  const player = useRef<HTMLAudioElement | null>(null)
  const volume = useRef(level)
  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (!event.defaultPrevented && event.ctrlKey && !event.altKey && !event.shiftKey && !event.metaKey &&
          !event.repeat && !event.isComposing && event.key.toLowerCase() === 'm') {
        event.preventDefault()
        update({ sounds: !prefs.sounds })
      }
    }
    window.addEventListener('keydown', shortcut)
    return () => window.removeEventListener('keydown', shortcut)
  }, [prefs.sounds, update])
  useEffect(() => {
    function changedTrack(event: Event) {
      if (!useDefault && (event as CustomEvent<AudioScene>).detail === scene) refresh(n => n + 1)
    }
    window.addEventListener(changed, changedTrack)
    return () => window.removeEventListener(changed, changedTrack)
  }, [scene,useDefault])
  useEffect(() => {
    volume.current = level
    if (player.current) player.current.volume = level
  }, [level])
  useEffect(() => {
    if (!scene || !enabled) return
    const events = new AbortController()
    const { signal } = events
    let url: string | undefined
    function play() {
      const audio = player.current
      if (audio?.paused && !document.hidden && !signal.aborted)
        void audio.play().catch(() => { /* Browser requires a gesture. Retry on the next one. */ })
    }
    function pause() { player.current?.pause() }
    const selected = useDefault ? Promise.resolve(undefined) : localTrack(scene).catch(() => undefined)
    void selected.then(async file => {
      if (signal.aborted) return
      if (file) url = URL.createObjectURL(file)
      else if (!(await sceneMusic())[scene] || signal.aborted) return
      const audio = new Audio(url ?? '/api/music/' + scene)
      player.current = audio
      audio.loop = true
      audio.volume = volume.current
      play()
    }).catch(() => { /* An unavailable scene stays silent. */ })
    document.addEventListener('visibilitychange', () => document.hidden ? pause() : play(), { signal })
    window.addEventListener('pagehide', pause, { signal })
    window.addEventListener('pageshow', play, { signal })
    document.addEventListener('pointerdown', play, { signal })
    document.addEventListener('keydown', play, { signal })
    return () => {
      events.abort()
      pause()
      player.current?.removeAttribute('src')
      player.current?.load()
      player.current = null
      if (url) URL.revokeObjectURL(url)
    }
  }, [scene, enabled, revision, useDefault])
}
