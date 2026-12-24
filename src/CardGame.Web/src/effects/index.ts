import { gsap } from 'gsap'
import type { BattleCue } from '../game/protocol'
import { cutIn, faceAssets, titleInk } from './inscriptions'
import { handOrigin, Layout, type Spot } from './layout'
import { paint } from './paint'
import { Stage } from './stage'
import { clamp, schedule, type BattleDirector, type BattleDirectorOptions, type Beat } from './timeline'

export type { BattleDirector, BattleDirectorOptions } from './timeline'

interface Entry {
  beat: Beat
  origin?: Spot
  applied: boolean
}

export async function createBattleDirector(host: HTMLElement, options: BattleDirectorOptions): Promise<BattleDirector> {
  const stage = await Stage.create(host)
  const entries: Entry[] = []
  const portraits = new Map<number, string>()
  let poses = new Map<HTMLElement, string>()
  let cursor = 0
  let next = 0
  let end = 0
  let speed = 1
  let last = 0
  let ticking = false
  let held = false
  let previewing = false
  let destroyed = false
  let generation = 0

  function positionPortraits(shifts: Map<HTMLElement, string>) {
    for (const el of poses.keys()) {
      if (!shifts.has(el)) el.style.removeProperty('translate')
    }
    for (const [el, offset] of shifts) el.style.translate = offset
    poses = shifts
  }

  function render() {
    stage.begin()
    const layout = new Layout(host, stage, options)
    for (const { beat, origin } of entries) {
      if (beat.start <= cursor && cursor < beat.end) paint(layout, beat, cursor, origin)
    }
    positionPortraits(layout.shifts)
    stage.end()
  }

  function pause() {
    if (ticking) gsap.ticker.remove(tick)
    ticking = false
  }

  function clear() {
    if (destroyed) return
    generation++
    pause()
    entries.length = 0
    cursor = next = end = 0
    held = false
    previewing = false
    positionPortraits(new Map())
    stage.begin()
    stage.end()
  }

  function advance(time: number) {
    cursor = time
    const stamp = generation
    for (const entry of entries) {
      if (entry.beat.impact > time) break
      if (!entry.applied) {
        entry.applied = true
        options.onImpact(entry.beat.cue, held)
        if (generation !== stamp) return
      }
    }
    if (previewing && options.onProgress) {
      options.onProgress(clamp(time / end))
      if (generation !== stamp) return
    }
    if (!held && time >= end) {
      clear()
      options.onIdle()
    } else {
      while (entries.length && entries[0].beat.end <= time) entries.shift()
      render()
    }
  }

  function tick() {
    if (!ticking || destroyed) return
    const now = performance.now()
    const dt = Math.min((now - last) / 1000, 0.12)
    last = now
    // Catch up on long AI turns without ever discarding an impact or changing
    // the order of visible updates. Ease back to normal for the newest move.
    const catchup = previewing || speed >= 4 ? 1 : Math.max(1, Math.min(2, (end - cursor) / 2.8))
    advance(cursor + dt * speed * catchup)
  }

  function play() {
    if (held || destroyed || !entries.length || speed <= 0 || ticking) return
    last = performance.now()
    ticking = true
    gsap.ticker.add(tick)
  }

  function append(cues: BattleCue[]) {
    const rect = host.getBoundingClientRect()
    for (const cue of cues) {
      const beat = schedule(cue, Math.max(next, cursor))
      if (cue.kind === 'Card' || cue.kind === 'Response' || cue.kind === 'Judgment') faceAssets(stage, cue, options.cardArt)
      if (cue.kind === 'Skill' || cue.kind === 'Weapon' || cue.cardKind === 'Dodge') stage.image(options.portrait(cue.sourceSeat))
      entries.push({ beat, origin: handOrigin(cue, options, rect), applied: false })
      next = beat.next
      end = Math.max(end, beat.end)
    }
  }

  function repaintHeldFrame() {
    if (!destroyed && !ticking && entries.length) render()
  }

  function onVisibilityChange() {
    if (document.hidden && !held && ticking) advance(end)
  }

  const resize = new ResizeObserver(repaintHeldFrame)
  resize.observe(host)
  stage.onLoad = repaintHeldFrame
  document.addEventListener('visibilitychange', onVisibilityChange)

  return {
    preparePortrait(seat, actor, skills) {
      const portrait = options.getSeat(seat)?.querySelector<HTMLImageElement>('[data-fx-portrait]')
      if (!portrait || destroyed || portraits.get(seat) === portrait.src) return
      const url = portrait.src
      portraits.set(seat,url)
      stage.image(url)
      void portrait.decode().then(() => {
        if (portrait.src === url && !destroyed) stage.prepare(() => cutIn(stage,portrait))
      }).catch(() => {})
      for (const skill of skills) stage.prepare(() => titleInk(stage,skill,actor))
    },
    clear,
    step() {
      if (destroyed || previewing || !entries.length) return
      pause()
      speed = 0
      const upcoming = entries.find(entry => !entry.applied)
      advance(upcoming ? upcoming.beat.impact : end)
    },
    enqueue(cues) {
      if (destroyed || cues.length === 0) return
      if (previewing) clear()
      append(cues)
      if (document.hidden) advance(end)
      else play()
    },
    preview(cues, progress) {
      if (destroyed) return
      clear()
      if (!cues.length) return
      append(cues)
      previewing = true
      held = progress !== undefined
      advance(progress !== undefined && Number.isFinite(progress) ? clamp(progress) * end : 0)
      if (!held) play()
    },
    setSpeed(multiplier) {
      speed = Number.isFinite(multiplier) ? Math.max(0, multiplier) : 1
      if (speed > 0) {
        held = false
        play()
      } else pause()
    },
    destroy() {
      if (destroyed) return
      clear()
      destroyed = true
      resize.disconnect()
      document.removeEventListener('visibilitychange', onVisibilityChange)
      stage.destroy()
    },
  }
}
