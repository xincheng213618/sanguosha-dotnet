import { useEffect, useRef } from 'react'
import type { BattleCue, GameSnapshot } from './game/protocol'
import { useBattleScene } from './localAudio'
import type { Preferences } from './preferences'
import { allVoices, voiceFor, voiceUrl, type Voice } from './voices'
import { priority, soundFor, type Notice, type Sound } from './battleFeedback'

// Only the explicitly enumerated, locally authored short table sounds enter the web build.
const files = import.meta.glob<string>(
  '../../CardGame.Wpf/Assets/Audio/{card,response,draw,hit,thunder,fire,recover,dying,death,stoneaxe,qinglong,prompt,yourturn,victory,defeat}.wav',
  { eager: true, query: '?url', import: 'default' },
)

interface Playback {
  play: (cue: BattleCue) => void
  prepare: (cues: BattleCue[], game: GameSnapshot, prefs: Preferences) => void
  batch: (cues: BattleCue[], notice?: Notice) => void
  notify: (notice?: Notice) => void
  configure: (volume: number, voice: boolean) => void
  stop: () => void
}

function outputFor(context: AudioContext, training: boolean, cancel: AbortController): Playback {
  const { signal } = cancel
  const output = context.createGain()
  output.connect(context.destination)
  const buffers = new Map<string, AudioBuffer>()
  const playing = new Map<AudioBufferSourceNode, Sound>()
  const last = new Map<Sound, number>()
  let say: AudioBufferSourceNode | undefined
  let speech: AbortController | undefined
  let voices: Voice[] = []
  let canSpeak = false
  const lines = new Map<number, Voice>()
  for (const [path, url] of Object.entries(files)) {
    const name = path.slice(path.lastIndexOf('/') + 1, -4)
    if (training && ['prompt','yourturn','victory','defeat'].includes(name)) continue
    void fetch(url, { signal }).then(r => r.arrayBuffer())
      .then(bytes => context.decodeAudioData(bytes)).then(buffer => buffers.set(name, buffer))
      .catch(() => { /* Optional cue. A missing file never delays input. */ })
  }
  function ready() { return !signal.aborted && !document.hidden && context.state === 'running' }
  function resume() {
    if (context.state === 'suspended' && !document.hidden) void context.resume().catch(() => {})
  }
  function stopVoice() {
    speech?.abort()
    speech = undefined
    say?.stop()
    say = undefined
  }
  function stop() {
    stopVoice()
    lines.clear()
    for (const source of playing.keys()) source.stop()
    playing.clear()
    last.clear()
  }
  function configure(volume: number, voice: boolean) {
    output.gain.value = volume
    if (voice && !canSpeak && !training)
      void allVoices().then(items => { if (!signal.aborted) voices = items })
    if (!voice) { lines.clear(); stopVoice() }
    canSpeak = voice
  }
  function playSound(name?: Sound) {
    if (!name || !ready()) return
    const buffer = buffers.get(name)
    if (!buffer || context.currentTime - (last.get(name) ?? -1) < .065) return
    if (playing.size >= 4) {
      const victim = [...playing].sort((a,b) => priority[a[1]] - priority[b[1]])[0]
      if (priority[victim[1]] > priority[name]) return
      victim[0].stop()
      playing.delete(victim[0])
    }
    const source = context.createBufferSource()
    source.buffer = buffer
    source.connect(output)
    source.onended = () => playing.delete(source)
    playing.set(source, name)
    last.set(name, context.currentTime)
    source.start()
  }
  async function speak(voice: Voice) {
    if (!canSpeak || !ready()) return
    stopVoice()
    const request = speech = new AbortController()
    const now = performance.now()
    try {
      const response = await fetch(voiceUrl(voice), { signal: request.signal })
      if (!response.ok) return
      const data = await context.decodeAudioData(await response.arrayBuffer())
      if (request.signal.aborted || !ready() || !canSpeak || performance.now() - now > 750) return
      const source = say = context.createBufferSource()
      source.buffer = data
      source.connect(output)
      source.onended = () => { if (say === source) say = undefined }
      source.start()
    } catch { /* Do not substitute another recording for a missing or late exact match. */ }
  }
  function prepare(cues: BattleCue[], game: GameSnapshot, prefs: Preferences) {
    if (!canSpeak || !voices.length || !ready()) return
    // Freeze public owner and skin at the observed update, before later revelations.
    for (let index = cues.length - 1; index >= 0; index--) {
      const cue = cues[index]
      const match = voiceFor(voices, cue, game, prefs)
      if (match) {
        if (lines.size >= 64) lines.delete(lines.keys().next().value!)
        lines.set(cue.sequence, match)
        return
      }
    }
  }
  function speakFor(cue: BattleCue) {
    const line = lines.get(cue.sequence)
    if (line) { lines.delete(cue.sequence); void speak(line) }
  }
  function play(cue: BattleCue) {
    playSound(soundFor(cue))
    speakFor(cue)
  }
  function batch(cues: BattleCue[], notice?: Notice) {
    const unique = new Set(cues.map(soundFor).filter((name): name is Sound => !!name))
    if (notice) unique.add(notice)
    const ordered = [...unique].sort((a,b) => priority[b] - priority[a])
    for (const name of ordered.slice(0, priority[ordered[0]] === 100 ? 1 : 2)) playSound(name)
    for (const cue of cues) speakFor(cue)
  }
  document.addEventListener('visibilitychange', () => { if (document.hidden) stop() }, { signal })
  window.addEventListener('pagehide', stop, { signal })
  document.addEventListener('pointerdown', resume, { signal })
  document.addEventListener('keydown', resume, { signal })
  return { play, stop, configure, prepare, batch, notify: playSound }
}

export function useBattleSounds(prefs: Preferences, game?: GameSnapshot) {
  useBattleScene(game?.status === 'Completed')
  const playback = useRef<Playback | null>(null)
  const { volume, voices: voice } = prefs
  const enabled = prefs.sounds && volume > 0
  const training = !game
  useEffect(() => {
    if (!enabled || !window.AudioContext) return
    let context: AudioContext
    try { context = new AudioContext() } catch { return }
    const cancel = new AbortController()
    const current = outputFor(context, training, cancel)
    playback.current = current
    return () => {
      playback.current = null
      cancel.abort()
      current.stop()
      void context.close().catch(() => {})
    }
  }, [enabled, training])
  useEffect(() => { playback.current?.configure(volume, voice) }, [enabled, training, voice, volume])
  return playback
}
