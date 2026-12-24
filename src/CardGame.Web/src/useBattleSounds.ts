import { useEffect, useRef } from 'react'
import type { BattleCue } from './game/protocol'

// Only the project's own short table cues enter the browser bundle.
const files = import.meta.glob<string>(
  '../../CardGame.Wpf/Assets/Audio/{card,response,draw,hit,thunder,fire,recover,dying,death,stoneaxe,qinglong}.wav',
  { eager: true, query: '?url', import: 'default' },
)

function soundFor(cue: BattleCue) {
  switch (cue.kind) {
    case 'Card': case 'Judgment': return 'card'
    case 'Response': return 'response'
    case 'Draw': return 'draw'
    case 'Damage': return cue.nature === 'Fire' ? 'fire' : cue.nature === 'Thunder' ? 'thunder' : 'hit'
    case 'HpLoss': return 'hit'
    case 'Recovery': return 'recover'
    case 'Death': return 'death'
    case 'Dying': return 'dying'
    case 'Weapon':
      if (cue.cardKind === 'StoneAxe') return 'stoneaxe'
      if (cue.cardKind === 'QinglongCrescentBlade') return 'qinglong'
  }
}

export function useBattleSounds(enabled: boolean) {
  const playback = useRef<{ play: (cue: BattleCue) => void; stop: () => void }>(null)
  useEffect(() => {
    if (!enabled || !window.AudioContext) return
    let context: AudioContext
    try { context = new AudioContext() } catch { return }
    const output = context.createGain()
    output.gain.value = 0.45
    output.connect(context.destination)
    const requests = new AbortController()
    const buffers = new Map<string,AudioBuffer>()
    const voices = new Set<AudioBufferSourceNode>()
    for (const [path,url] of Object.entries(files)) {
      const name = path.slice(path.lastIndexOf('/') + 1, -4)
      void fetch(url, {signal: requests.signal}).then(r => r.arrayBuffer())
        .then(bytes => context.decodeAudioData(bytes)).then(buffer => buffers.set(name, buffer))
        .catch(() => { /* Optional local sound: never delay an impact or retry it late. */ })
    }
    function resume() {
      if (context.state === 'suspended') void context.resume().catch(() => {})
    }
    function stop() {
      for (const source of voices) source.stop()
      voices.clear()
    }
    function play(cue: BattleCue) {
      if (document.hidden || context.state !== 'running') return
      const name = soundFor(cue)
      const buffer = name && buffers.get(name)
      if (!buffer) return
      if (voices.size >= 4) {
        const first = voices.values().next().value!
        first.stop()
        voices.delete(first)
      }
      const source = context.createBufferSource()
      source.buffer = buffer
      source.connect(output)
      source.onended = () => voices.delete(source)
      voices.add(source)
      source.start()
    }
    const options = {signal: requests.signal}
    document.addEventListener('visibilitychange', () => { if (document.hidden) stop() }, options)
    document.addEventListener('pointerdown', resume, options)
    document.addEventListener('keydown', resume, options)
    playback.current = {play, stop}
    return () => {
      playback.current = null
      requests.abort()
      stop()
      void context.close().catch(() => {})
    }
  }, [enabled])
  return playback
}
