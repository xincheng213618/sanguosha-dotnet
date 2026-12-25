import { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { ArrowLeft, ArrowRight, Pause, Play, RotateCcw, Sparkles, StepBack, StepForward, Volume2, VolumeX } from 'lucide-react'
import type { BattleCue } from './game/protocol'
import { impact, type VisibleTable } from './game/visible'
import type { Profile } from './preferences'
import { useDirector } from './useEffects'
import { useBattleSounds } from './useBattleSounds'
import { Fullscreen } from './Controls'
import { Table } from './Table'
import { effects, isSettlement, roster, scene, settlements, tricks, type Effect } from './practiceScenes'
import './practice.css'

export function Practice({ profile, close, harvest }: { profile: Profile; close: () => void; harvest?: boolean }) {
  const [from, setFrom] = useState(harvest ? 2 : 0)
  const [to, setTo] = useState(4)
  const [effect, setEffect] = useState<Effect>(harvest ? '五谷丰登' : '火杀')
  const onTricks = tricks.some(t => t === effect)
  const onSettlement = isSettlement(effect)
  const presets = onSettlement ? settlements : onTricks ? tricks : effects
  const battle = useMemo(() => scene(effect, from, to), [effect, from, to])
  const [frame, show] = useState<VisibleTable>()
  const visible = frame ?? battle.initial
  const media = useMemo(() => matchMedia('(prefers-reduced-motion: reduce)'), [])
  const [reduced, setReduced] = useState(media.matches)
  useEffect(() => {
    const change = () => setReduced(media.matches)
    media.addEventListener('change', change)
    return () => media.removeEventListener('change', change)
  }, [media])
  const motion = profile.prefs.effects && !reduced
  const [serial, rewind] = useState(0)
  const [moving, setMoving] = useState(false)
  const [paused, setPaused] = useState(false)
  const slider = useRef<HTMLInputElement>(null)
  const percent = useRef<HTMLSpanElement>(null)
  // The clock ticks every frame. Only the transport needs each new value.
  function setProgress(value: number) {
    if (slider.current) slider.current.value = String(value)
    if (percent.current) percent.current.textContent = value + '%'
  }
  const [speed, setSpeed] = useState(1)
  const sounds = useBattleSounds(profile.prefs)
  function apply(current: VisibleTable, cue: BattleCue) {
    const next = impact(current, cue)
    if (battle.showTransfers) {
      // These demonstrations have a single public use and a fixed sequence of
      // transfers. Live games use only the server's publicHands projection.
      if (cue.kind === 'Card' && cue.sourceSeat !== current.viewer)
        return { ...next, players:next.players.map(p => p.seat === cue.sourceSeat ?
          {...p,handCount:Math.max(0,p.handCount-1)} : p) }
      const seat = cue.targetSeats[0]
      if (cue.kind === 'CardTransfer' && seat != null && seat !== current.viewer) {
        const card = cue.harvest?.slot != null ? next.harvest?.slots[cue.harvest.slot]?.card : cue.publicCard
        if (card) {
          const {kind,suit,rank,rankText,displayName} = card
          return {...next,publicHands:{...next.publicHands,[seat]:[{kind,suit,rank,rankText,displayName}]}}
        }
      }
      return next
    }
    // The basic presets keep the same six launch points when scrubbing.
    return { ...next, players: next.players.map((p,i) => ({...p, hand:battle.initial.players[i].hand,
      handCount:battle.initial.players[i].handCount})) }
  }
  function present(cue: BattleCue, scrubbing: boolean) {
    if (scrubbing) return
    sounds.current?.play(cue)
    show(current => apply(current ?? battle.initial, cue))
  }
  function finish() {
    setMoving(false)
    setProgress(100)
  }
  const {director,host,failed} = useDirector(0, visible, paused ? 0 : speed, present, finish,
    value => setProgress(Math.round(100 * value)), motion)
  const still = !motion || failed
  const ready = still || !!director
  const clock = useRef({ time:0, index:0 })
  const seekTo = useRef<number | undefined>(undefined)

  useEffect(() => {
    if (director) roster.forEach(([,name,skill],seat) => director.preparePortrait(seat,name,[skill]))
  }, [director])

  useLayoutEffect(() => {
    show(undefined)
    setProgress(0)
    setMoving(ready)
    setPaused(false)
    clock.current = { time:0, index:0 }
    if (!still) director?.preview(battle.cues)
  }, [director, battle, serial, still, ready])

  // When motion is off there is no canvas or ticker. Keep the same impact
  // times and count only elapsed playing time across speed changes and seeks.
  useEffect(() => {
    if (!still || paused || !moving) return
    const position = clock.current
    const started = performance.now()
    const resume = position.time
    let timer = 0
    function tick() {
      position.time = resume + (performance.now() - started) * speed / 1000
      while (position.index < battle.beats.length && battle.beats[position.index].impact <= position.time) {
        present(battle.beats[position.index++].cue, false)
      }
      if (position.time >= battle.duration) return finish()
      setProgress(Math.round(position.time * 100 / battle.duration))
      const next = battle.beats[position.index]?.impact ?? battle.duration
      timer = window.setTimeout(tick, Math.min(80, (next - position.time) * 1000 / speed))
    }
    tick()
    return () => clearTimeout(timer)
  }, [battle, serial, still, moving, paused, speed])

  // A seek may replace a one-card row with three cards. Restore the DOM
  // first, then measure its slots and paint the held frame without sound.
  useLayoutEffect(() => {
    if (seekTo.current == null) return
    director?.preview(battle.cues, seekTo.current)
    seekTo.current = undefined
  }, [battle, director, frame])

  function seek(position: number) {
    sounds.current?.stop()
    setPaused(true)
    setMoving(position < 100)
    // Keep 100% exactly equal to the last instant, even for a zero-length close.
    const time = position / 100 * battle.duration
    let table = battle.initial
    clock.current = { time, index:0 }
    for (const beat of battle.beats) {
      if (beat.impact > time) break
      table = apply(table, beat.cue)
      clock.current.index++
    }
    if (!still) seekTo.current = position / 100
    show({...table})
    setProgress(position)
  }

  function step(direction: 1 | -1) {
    const index = visible.log.length + direction - 1
    if (index < 0) return seek(0)
    const hit = battle.beats[index].impact
    const next = battle.beats[index + 1]?.impact ?? battle.duration
    const at = Math.min(hit + .11, (hit + next) / 2)
    seek(Math.round(at * 100 / battle.duration))
  }

  function play(next: Effect = effect) {
    sounds.current?.stop()
    show(undefined)
    setEffect(next)
    setPaused(false)
    rewind(v => v + 1)
  }
  function choose(label: string, value: number, other: number, select: (id: number)=>void) {
    return <select aria-label={label} value={value} onChange={e => { select(+e.target.value); play() }}>
      {battle.initial.players.map(p => <option key={p.seat} value={p.seat} disabled={other === p.seat}>{p.generalName}</option>)}
    </select>
  }
  return <main className="battle practice">
    <header className="bar game-nav">
      <div className="tools">
        <button className="text-button" onClick={close}><ArrowLeft/>大厅</button>
        <div className="segments preview-group">
          <button aria-pressed={!onTricks && !onSettlement} onClick={() => play('火杀')}>基础与技能</button>
          <button aria-pressed={onTricks} onClick={() => play('万箭齐发')}>锦囊与判定</button>
          <button aria-pressed={onSettlement} onClick={() => play('决斗回杀')}>实战结算</button>
        </div>
      </div>
      <h1>演武场</h1>
      <div className="tools">
        {choose('出手武将',from,to,setFrom)}<ArrowRight size={17}/>{choose('目标武将',to,from,setTo)}
        <button className="icon motion-option" role="switch" aria-label="战斗特效"
          aria-checked={motion} disabled={reduced} title={reduced ? '系统已减少动态效果' : motion ? '关闭战斗特效' : '开启战斗特效'}
          onClick={() => { profile.update({effects:!profile.prefs.effects}); play() }}><Sparkles/></button>
        <button className="icon sound-option" aria-label="战斗音效" aria-pressed={profile.prefs.sounds}
          title={profile.prefs.sounds ? '关闭战斗音效' : '开启战斗音效'}
          onClick={() => profile.update({sounds:!profile.prefs.sounds})}>
          {profile.prefs.sounds ? <Volume2/> : <VolumeX/>}
        </button>
        <Fullscreen/>
      </div>
    </header>
    <Table viewer={0} profile={profile} prefs={paused || still ? {...profile.prefs,effects:false} : profile.prefs} table={visible} practice controls={
      <div className="practice-panel">
        <div className={'presets' + (onTricks || onSettlement ? ' trick-presets' : '')}>{presets.map(e => <button key={e} disabled={!ready} aria-pressed={e === effect}
          onClick={() => play(e)}>{e}</button>)}</div>
        <div className="transport">
          <button className="icon" aria-label="重播" title="重播" disabled={!ready} onClick={() => play()}><RotateCcw/></button>
          <button className="icon" aria-label={moving && !paused ? '暂停' : '播放'} disabled={!ready}
            onClick={() => moving ? setPaused(!paused) : play()}>{moving && !paused ? <Pause/> : <Play/>}</button>
          {onSettlement && <>
            <button className="icon" aria-label="上一步" title="上一步" disabled={!ready || !visible.log.length}
              onClick={() => step(-1)}><StepBack/></button>
            <span className="practice-count" aria-label="结算步骤">{visible.log.length}/{battle.beats.length}</span>
            <button className="icon" aria-label="下一步" title="下一步" disabled={!ready || visible.log.length >= battle.beats.length}
              onClick={() => step(1)}><StepForward/></button>
          </>}
          <input type="range" min="0" max="100" step="1" ref={slider} defaultValue="0" aria-label="演出进度"
            disabled={!ready} onChange={e => seek(+e.target.value)}/>
          <span className="practice-progress" ref={percent}>0%</span>
          <select aria-label="预览速度" value={speed} onChange={e => setSpeed(+e.target.value)}>
            {[.25,.5,.7,1,2].map(n => <option key={n} value={n}>{n}×</option>)}
          </select>
        </div>
        {!ready && <span>正在载入特效</span>}
      </div>}/>
    <div className="fx-host" aria-hidden="true" ref={host}/>
  </main>
}
