import { gsap } from 'gsap'
import { cutIn, faceAssets, titleInk } from './inscriptions'
import { cardOrigin, Layout, type Spot } from './layout'
import { targetMove } from '../game/movement'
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
  let end = 0
  let contact = 0
  let deadline: number | undefined
  let rate = 1
  let painted = false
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
    // Public draft pickups are DOM animations. Don't clear a full-size GPU
    // surface on every frame of a sequence that has no canvas artwork.
    if (!entries.some(({ beat }) => beat.start <= cursor && cursor < beat.end)) {
      erase()
      return
    }
    stage.begin()
    const layout = new Layout(host, stage, options)
    for (const { beat, origin } of entries) {
      if (beat.start <= cursor && cursor < beat.end) paint(layout, beat, cursor, origin)
    }
    positionPortraits(layout.shifts)
    stage.end()
    painted = true
  }

  function erase() {
    if (!painted) return
    positionPortraits(new Map())
    stage.begin()
    stage.end()
    painted = false
  }

  function pause() {
    if (ticking) gsap.ticker.remove(tick)
    ticking = false
  }

  function clear() {
    if (destroyed) return
    generation++
    pause()
    window.clearTimeout(deadline)
    deadline = undefined
    entries.length = 0
    cursor = end = contact = 0
    rate = 1
    held = false
    previewing = false
    erase()
  }

  function advance(time: number, draw = true) {
    cursor = time
    const stamp = generation
    for (const entry of entries) {
      if (entry.beat.impact > time) break
      if (!entry.applied) {
        entry.applied = true
        options.onImpact(entry.beat.cue, held, entry.beat.group)
        if (generation !== stamp) return
      }
    }
    if (previewing && options.onProgress) {
      options.onProgress(clamp(time / end))
      if (generation !== stamp) return
    }
    if (!previewing && time >= contact) {
      window.clearTimeout(deadline)
      deadline = undefined
      contact = Infinity
      options.onIdle()
      if (generation !== stamp) return
    }
    if (!held && time >= end) {
      const practice = previewing
      clear()
      if (practice) options.onIdle()
    } else {
      while (entries.length && entries[0].beat.end <= time) entries.shift()
      if (draw) render()
    }
  }

  function releaseDecision() {
    // Chromium can run timers before the first composite resumes. Commit the
    // facts on time, but let the first real frame show contact once. A newer
    // batch, a hidden tab or a long suspension must discard the leftover art.
    const tail = (end - contact) / rate
    if (document.hidden || tail <= 0) return advance(end)
    const stamp = generation
    advance(contact, painted)
    if (stamp !== generation) return
    last = 0
    deadline = window.setTimeout(clear, tail * 1000)
  }

  function tick() {
    if (!ticking || destroyed) return
    const now = performance.now()
    const dt = last ? (now - last) / 1000 : 0
    last = now
    // The live clock includes dropped frames. Only a practice replay may
    // stretch after a slow frame to keep the demonstration easy to follow.
    advance(cursor + (previewing ? Math.min(dt, 0.12) * speed : dt * rate))
  }

  function play() {
    if (held || destroyed || !entries.length || speed <= 0 || ticking) return
    last = performance.now()
    ticking = true
    gsap.ticker.add(tick)
  }

  function append(beats: Beat[]) {
    const rect = host.getBoundingClientRect()
    for (const beat of beats) {
      const {cue} = beat
      if (cue.kind === 'Card' || cue.kind === 'Response' ||
          (cue.kind === 'Judgment' || cue.kind === 'PublicReveal' || cue.kind === 'LightningTransfer') && cue.cardKind ||
          (targetMove(cue) && cue.originZone !== 'Hand' && cue.publicCard)) faceAssets(stage, cue, options.cardArt)
      if (cue.kind === 'Skill' || cue.kind === 'Weapon' || cue.cardKind === 'Dodge') stage.image(options.portrait(cue.sourceSeat))
      entries.push({ beat, origin: cardOrigin(cue, options, rect), applied: false })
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
    enqueue(live) {
      if (destroyed || !live.beats.length) return
      clear()
      const started = performance.now()
      rate = live.rate
      contact = live.contact
      append(live.beats)
      end = Math.max(end, contact)
      if (document.hidden) advance(end)
      else {
        // An occluded tab can stop receiving frames. Neither a decision
        // nor the next store may depend on drawing the final frame.
        const remaining = 1000 * contact / rate - (performance.now() - started)
        deadline = window.setTimeout(releaseDecision, Math.max(0, remaining))
        play()
      }
    },
    preview(cues, progress) {
      if (destroyed) return
      clear()
      if (!cues.length) return
      let next = 0
      append(cues.map(cue => {
        const beat = schedule(cue, next)
        next = beat.next
        return beat
      }))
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
