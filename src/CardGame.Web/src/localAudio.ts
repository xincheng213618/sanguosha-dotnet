import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react'
import type { Profile } from './preferences'

export type AudioScene = 'lobby' | 'battle'
const dbName = 'card.local-audio'
const storeName = 'tracks'
const changed = 'card-track-changed'
const sceneChanged = 'card-scene-changed'

// Files are selected by the user and stored as files in this origin's IndexedDB.
// No music URL, remote source, installer asset or path from a settings file is used.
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
  const enabled = prefs.sounds && prefs.music && prefs.volume > 0
  const player = useRef<HTMLAudioElement | null>(null)
  const volume = useRef(prefs.volume)
  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (event.ctrlKey && !event.altKey && !event.shiftKey && !event.metaKey &&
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
      if ((event as CustomEvent<AudioScene>).detail === scene) refresh(n => n + 1)
    }
    window.addEventListener(changed, changedTrack)
    return () => window.removeEventListener(changed, changedTrack)
  }, [scene])
  useEffect(() => {
    volume.current = prefs.volume
    if (player.current) player.current.volume = prefs.volume * .28
  }, [prefs.volume])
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
    void localTrack(scene).then(file => {
      if (signal.aborted || !file) return
      url = URL.createObjectURL(file)
      const audio = new Audio(url)
      player.current = audio
      audio.loop = true
      audio.volume = volume.current * .28
      play()
    }).catch(() => { /* Local storage is optional. */ })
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
  }, [scene, enabled, revision])
}
