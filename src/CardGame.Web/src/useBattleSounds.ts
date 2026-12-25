import { useEffect, useRef } from 'react'
import type { BattleCue, GameSnapshot } from './game/protocol'
import { useBattleScene } from './localAudio'
import type { Preferences } from './preferences'
import { allVoices, voiceFor, voiceUrl, type Voice } from './voices'
import { requirePortraitIndex } from './art'
import { priority, soundFor, type Notice, type Sound } from './battleFeedback'

// Only the explicitly enumerated, locally authored short table sounds enter the web build.
const files = import.meta.glob<string>(
  '../../CardGame.Wpf/Assets/Audio/{card,response,draw,hit,thunder,fire,recover,dying,death,stoneaxe,qinglong,prompt,yourturn,victory,defeat}.wav',
  { eager: true, query: '?url', import: 'default' },
)

interface Playback {
  play: (cue: BattleCue, group?: BattleCue[]) => void
  prepare: (cues: BattleCue[], game: GameSnapshot, prefs: Preferences) => void
  batch: (cues: BattleCue[], notice?: Notice) => void
  notify: (notice?: Notice) => void
  configure: (prefs: Preferences) => void
  stop: () => void
}

type Channel = 'card' | 'effect'
type Speech = { owner:string; request:AbortController; source?:AudioBufferSourceNode }
const channelFor = (name:Sound):Channel => name === 'card' || name === 'response' ? 'card' : 'effect'

function outputFor(context: AudioContext, training: boolean, cancel: AbortController): Playback {
  const { signal } = cancel
  const output = context.createGain()
  output.connect(context.destination)
  const gains = {card:context.createGain(), effect:context.createGain(), voice:context.createGain()}
  for (const gain of Object.values(gains)) gain.connect(output)
  const loading: Partial<Record<Channel,AbortController>> = {}
  const buffers = new Map<string, AudioBuffer>()
  const playing = new Map<AudioBufferSourceNode, Sound>()
  const last = new Map<Sound, number>()
  const speaking = new Set<Speech>()
  let avoidOverlap = true
  let voices: Promise<Voice[]> | undefined
  let generation = 0
  let canSpeak = false
  const lines = new Map<number, Promise<Voice | undefined>>()
  function setChannel(channel:Channel, level:number) {
    gains[channel].gain.value = level
    if (!level) {
      loading[channel]?.abort()
      delete loading[channel]
      for (const [source,name] of playing) if (channelFor(name) === channel) {
        source.stop()
        playing.delete(source)
      }
      return
    }
    if (loading[channel]) return
    const controller = loading[channel] = new AbortController()
    const active = AbortSignal.any([signal,controller.signal])
    for (const [path, url] of Object.entries(files)) {
      const name = path.slice(path.lastIndexOf('/') + 1, -4) as Sound
      if (channelFor(name) !== channel || buffers.has(name)) continue
      if (training && ['prompt','yourturn','victory','defeat'].includes(name)) continue
      void fetch(url,{signal:active}).then(r => r.arrayBuffer())
        .then(bytes => context.decodeAudioData(bytes)).then(buffer => {
          if (!active.aborted) buffers.set(name,buffer)
        }).catch(() => { /* Optional cue. A missing file never delays input. */ })
    }
  }
  function ready() { return !signal.aborted && !document.hidden && context.state === 'running' }
  function resume() {
    if (context.state === 'suspended' && !document.hidden) void context.resume().catch(() => {})
  }
  function stopVoice(line:Speech) {
    line.request.abort()
    line.source?.stop()
    speaking.delete(line)
  }
  function stop() {
    generation++
    speaking.forEach(stopVoice)
    lines.clear()
    for (const source of playing.keys()) source.stop()
    playing.clear()
    last.clear()
  }
  function configure(prefs:Preferences) {
    output.gain.value = prefs.volume
    setChannel('card',prefs.cardVolume)
    setChannel('effect',prefs.effectVolume)
    gains.voice.gain.value = prefs.voiceVolume
    const voice = !training && prefs.voices && prefs.voiceVolume > 0
    if (voice && !canSpeak) voices = allVoices()
    if (!voice) { generation++; lines.clear(); speaking.forEach(stopVoice) }
    if (prefs.avoidVoiceOverlap && !avoidOverlap) {
      const heard = new Set<string>()
      for (const line of speaking) {
        if (heard.has(line.owner)) stopVoice(line)
        else heard.add(line.owner)
      }
    }
    avoidOverlap = prefs.avoidVoiceOverlap
    canSpeak = voice
  }
  function playSound(name?: Sound) {
    if (!name || !ready() || !gains[channelFor(name)].gain.value) return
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
    source.connect(gains[channelFor(name)])
    source.onended = () => playing.delete(source)
    playing.set(source, name)
    last.set(name, context.currentTime)
    source.start()
  }
  async function speak(voice: Voice, now: number) {
    if (!canSpeak || !ready()) return
    // Reserve the owner during loading as well as playback. Repeating a
    // skill must not restart the current line. Death takes precedence.
    const owner = voice.generalId || voice.generalKey
    for (const active of speaking) if (active.owner === owner) {
      if (voice.role === 'death') stopVoice(active)
      else if (avoidOverlap) return
    }
    if (speaking.size >= 4) stopVoice(speaking.values().next().value!)
    const line:Speech = {owner,request:new AbortController()}
    const {request} = line
    speaking.add(line)
    try {
      const response = await fetch(voiceUrl(voice), { signal: request.signal })
      if (!response.ok) return
      const data = await context.decodeAudioData(await response.arrayBuffer())
      if (request.signal.aborted || !ready() || !canSpeak || performance.now() - now > 750) return
      const source = context.createBufferSource()
      source.buffer = data
      source.connect(gains.voice)
      source.onended = () => speaking.delete(line)
      source.start()
      line.source = source
    } catch { /* Do not substitute another recording for a missing or late exact match. */ }
    finally { if (!line.source) speaking.delete(line) }
  }
  function prepare(cues: BattleCue[], game: GameSnapshot, prefs: Preferences) {
    if (!canSpeak || !voices || !ready()) return
    // Freeze public owner and skin at the observed update, before later revelations.
    for (const cue of cues) {
      if (cue.kind !== 'Skill' && cue.kind !== 'Death') continue
      if (lines.size >= 64) lines.delete(lines.keys().next().value!)
      const match = Promise.all([voices, requirePortraitIndex()])
        .then(([catalog]) => voiceFor(catalog, cue, game, prefs))
        .catch(() => undefined)
      lines.set(cue.sequence, match)
    }
  }
  function speakFor(cue: BattleCue) {
    const line = lines.get(cue.sequence)
    if (!line) return
    lines.delete(cue.sequence)
    const stamp = generation, now = performance.now()
    void line.then(match => {
      if (match && stamp === generation && performance.now() - now < 750) void speak(match, now)
    })
  }
  function play(cue: BattleCue, group?: BattleCue[]) {
    playSound(soundFor(cue))
    // A visual beat can fold several passive skill cues into a card impact.
    if (group) group.forEach(speakFor)
    else speakFor(cue)
  }
  function batch(cues: BattleCue[], notice?: Notice) {
    const unique = new Set(cues.map(soundFor).filter((name): name is Sound => !!name && !!gains[channelFor(name)].gain.value))
    if (notice && gains.effect.gain.value) unique.add(notice)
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
  const training = !game
  const enabled = prefs.sounds && prefs.volume > 0 && (prefs.cardVolume > 0 || prefs.effectVolume > 0 ||
    !training && prefs.voices && prefs.voiceVolume > 0)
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
  useEffect(() => { playback.current?.configure(prefs) }, [enabled, training, prefs])
  return playback
}
