import { useEffect, useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react'
import type { BattleDirector } from './effects'
import { healthChange, liveSequence, playedCard, tableResult, type LiveSequence } from './effects/timeline'
import type { BattleCue, GameSnapshot, RoomConnection, RoomView } from './game/protocol'
import { api } from './transport'
import { centerCards, impact, latestCard, opening, retainedHands, type VisibleTable } from './game/visible'
import { harvestSnapshot } from './game/harvest'
import { cardArt } from './art'
import type { Preferences } from './preferences'
import { soundNotice } from './battleFeedback'
import { useBattleSounds } from './useBattleSounds'

export function useDirector(seat: number, table: VisibleTable, speed: number, onImpact: (cue: BattleCue, scrubbing: boolean, group?: BattleCue[]) => void, onIdle: () => void,
  onProgress?: (progress: number) => void, enabled = true) {
  const host = useRef<HTMLDivElement>(null)
  const [director, setDirector] = useState<BattleDirector>()
  const [failed, setFailed] = useState(false)
  const callbacks = useRef({ table, onImpact, onIdle, onProgress })
  useLayoutEffect(() => { callbacks.current = { table, onImpact, onIdle, onProgress } })
  useEffect(() => {
    if (!enabled) {
      setDirector(undefined)
      setFailed(false)
      return
    }
    const element = host.current!
    const board = element.parentElement!
    const getSeat = (s: number) => board.querySelector<HTMLElement>('[data-fx-seat="' + s + '"]')
    let active = true
    let instance: BattleDirector | undefined
    import('./effects').then(async ({createBattleDirector}) => {
      if (!active) return
      instance = await createBattleDirector(element, {
        getSeat,
        getHand: () => board.querySelector('[data-fx-hand]'),
        getCenter: cue => {
          const visible = callbacks.current.table
          if (!cue || cue.sequence === visible.lastCard?.sequence)
            return board.querySelector('[data-fx-center]')
          // Use the same rules as the card row, including interrupted duels and counters.
          const count = centerCards(visible, cue).length
          return board.querySelector(`[data-landing="${count}"]`)
        },
        getViewerSeat: () => seat,
        cardArt: kind => kind ? cardArt(kind) : undefined,
        portrait: s => getSeat(s)?.querySelector<HTMLImageElement>('[data-fx-portrait]')?.src,
        onImpact: (cue, scrubbing, group) => callbacks.current.onImpact(cue, scrubbing, group),
        onProgress: (progress: number) => callbacks.current.onProgress?.(progress),
        onIdle: () => callbacks.current.onIdle(),
      })
      if (!active) instance.destroy()
      else setDirector(instance)
    }).catch(error => {
      if (!active) return
      console.error('无法启动战斗渲染', error)
      setFailed(true)
    })
    return () => { active = false; instance?.destroy() }
  }, [seat,enabled])
  useLayoutEffect(() => { director?.setSpeed(speed) }, [speed,director])
  return { host, director, failed }
}

function snapshot(game: GameSnapshot, {cues,publicHands}: RoomView): VisibleTable {
  return { players: game.players, publicHands, viewer: game.humanSeat, current: game.currentSeat, log: cues, lastCard: latestCard(cues),
    harvest: harvestSnapshot(game, cues),
    piles: {draw:game.drawPileCount, discard:game.discardPileCount} }
}

const motionQuery = '(prefers-reduced-motion: reduce)'
const minimumShopTime = 3000

function motionChanges(refresh: () => void) {
  const query = matchMedia(motionQuery)
  query.addEventListener('change', refresh)
  return () => query.removeEventListener('change', refresh)
}

// Creating the table and decoding its portraits can take a full move on a
// cold browser. Start an untimed opening on the table's first frame. Keep a
// fallback for an occluded window that receives no animation frames.
function onFirstFrame(start: () => void) {
  function cancel() {
    cancelAnimationFrame(frame)
    clearTimeout(timer)
    document.removeEventListener('visibilitychange', run)
  }
  function run() {
    cancel()
    start()
  }
  const frame = requestAnimationFrame(run)
  const timer = window.setTimeout(run, 800)
  document.addEventListener('visibilitychange', run)
  return cancel
}

// Use the same contact times without starting a GPU renderer. A timeout
// tracks only the next visible change, including while assets initialize.
function playStatic({beats, rate, contact}: LiveSequence,
  apply: (cue: BattleCue, held: boolean, group?: BattleCue[]) => void, done: () => void) {
  const started = performance.now()
  let next = 0, timer = 0
  function cancel() {
    clearTimeout(timer)
    document.removeEventListener('visibilitychange', step)
  }
  function step() {
    const time = (performance.now() - started) * rate / 1000
    if (!document.hidden) {
      while (next < beats.length && beats[next].impact <= time) {
        const beat = beats[next++]
        apply(beat.cue, false, beat.group)
      }
      if (time < contact) {
        timer = window.setTimeout(step, ((beats[next]?.impact ?? contact) - time) * 1000 / rate)
        return
      }
    }
    cancel()
    done()
  }
  document.addEventListener('visibilitychange', step)
  step()
  return cancel
}

export function useLiveTable(view: RoomView, game: GameSnapshot, prefs: Preferences, seat?: RoomConnection | null, openingLead = 0) {
  const [table, show] = useState(() => snapshot(game, view))
  const [playing, setPlaying] = useState(false)
  const previous = useRef(view)
  const session = useRef(0)
  const sounds = useBattleSounds(prefs, game)
  const deferred = useRef<ReturnType<typeof soundNotice>>(undefined)
  const reduced = useSyncExternalStore(motionChanges, () => matchMedia(motionQuery).matches)
  const motion = prefs.effects && !reduced
  const lastMotion = useRef(motion)
  const cancelPending = useRef<() => void>(undefined)

  function settle() {
    cancelPending.current = undefined
    sounds.current?.notify(deferred.current)
    deferred.current = undefined
    const latest = previous.current
    show(snapshot(latest.game ?? game, latest))
    setPlaying(false)
  }

  function present(cue: BattleCue, _: boolean, group?: BattleCue[]) {
    sounds.current?.play(cue, group)
    show(current => group
      ? group.reduce((state, fact) => impact(state, fact, game.players), current)
      : impact(current, cue, game.players))
  }
  const { host, director, failed } = useDirector(view.viewerSeat, table, 1, present, settle, undefined, motion)

  function skipPlayback() {
    cancelPending.current?.()
    director?.clear()
    settle()
  }

  useEffect(() => {
    if (!director) return
    for (const p of table.players) {
      if (p.isGeneralPublic) director.preparePortrait(p.seat,p.generalName,(p.skills ?? []).map(s => s.name))
    }
  }, [director,table.players])

  useLayoutEffect(() => () => { session.current++; cancelPending.current?.() }, [])
  useLayoutEffect(() => {
    const old = previous.current
    previous.current = view
    const motionChanged = lastMotion.current !== motion
    lastMotion.current = motion
    if (old === view) {
      if (playing && motionChanged) skipPlayback()
      return
    }
    const cursor = old.cues.at(-1)?.sequence ?? 0
    const through = view.cues.at(-1)?.sequence ?? 0
    const reset = old.room.id !== view.room.id || old.viewerSeat !== view.viewerSeat ||
      game.revision < (old.game?.revision ?? 0) || through < cursor
    if (reset) session.current++
    const fresh = reset ? [] : view.cues.filter(c => c.sequence > cursor)
    if (seat?.roomId === view.room.id && seat.seat === view.viewerSeat && fresh.length && fresh[0].sequence > cursor + 1) {
      // Refill the public journal in the background. A late reply must never
      // replay a turn, overwrite a newer decision or cross a room/restore.
      const generation = session.current
      const after = Math.max(cursor, through - 400)
      const until = fresh[0].sequence - 1
      void api.cues(seat, after, until).then(prefix => {
        if (generation !== session.current || prefix.length !== until - after ||
            !prefix.every((c,i) => c.sequence === after + i + 1)) return
        show(current => ({ ...current, log: [
          ...current.log.filter(c => c.sequence <= after), ...prefix,
          ...current.log.filter(c => c.sequence > until),
        ].slice(-400) }))
      }, () => { /* The newest public tail remains authoritative. */ })
    }

    // Public shop entries live in the journal. They never take time from a
    // player's turn, trigger a cut-in or obstruct the other seat's shop.
    const animated = game.wushuang ? fresh.filter(c => c.kind !== 'DuelNotice') : fresh
    const notice = !reset && sounds.current ? soundNotice(old, view) : undefined
    if (!document.hidden && animated.length) sounds.current?.prepare(animated, game, prefs)
    const local = game.pendingDecision?.playerSeat === view.viewerSeat
    // At the first deal the duel emblem takes the place of overlapping
    // passive tactic cut-ins. Real plays, damage and other effects still run.
    const entering = !!game.wushuang && old.game?.turnNumber === 0 && game.turnNumber === 1
    const firstDeal = entering &&
      animated.every(c => c.kind === 'Turn' || c.kind === 'Draw' ||
        c.kind === 'Skill' && c.skillId?.startsWith('wushuang:tactic-'))
    // Shop time runs independently of the deck. A short remaining visit
    // should open immediately, even when the update contains a full AI turn.
    const shopping = game.wushuang?.canShop
    const clock = view.decisionClock
    const shopTime = (view.shopRemainingMilliseconds ?? Infinity) - minimumShopTime
    const budget = shopping ? Math.min(6, shopTime / 1000) : clock ? clock.delayMilliseconds / 1000 : Infinity
    // A clock refresh or another seat reconnecting is not a new play.
    if (playing && !reset && !motionChanged && !animated.length && !document.hidden &&
        budget > 0 && old.game?.revision === game.revision && old.decisionClock?.windowId === clock?.windowId &&
        old.game?.wushuang?.windowId === game.wushuang?.windowId &&
        old.game?.pendingDecision?.promptId.value === game.pendingDecision?.promptId.value &&
        old.room.phase === view.room.phase) return

    cancelPending.current?.()
    cancelPending.current = undefined
    const cards = animated.some(playedCard)
    const results = animated.some(c => healthChange(c) || tableResult(c))
    const immediate = reset || document.hidden || firstDeal || budget <= 0 ||
      (!cards && !results && (!motion || !director || shopping)) || game.pendingDecision?.kind === 'SelectGeneral'
    if (immediate) {
      director?.clear()
      deferred.current = undefined
      if (reset || document.hidden) sounds.current?.stop()
      else if (animated.length || notice) sounds.current?.batch(animated, notice)
      show(snapshot(game, view))
      setPlaying(false)
      return
    }
    if (notice) deferred.current = notice
    else if (old.game?.pendingDecision && !game.pendingDecision) deferred.current = undefined
    if (!animated.length) {
      if (playing) director?.clear()
      settle()
      return
    }

    // A newer authoritative batch supersedes any unfinished animation. Commit
    // its predecessor once before starting the new one, never queue behind it.
    if (playing && old.game) show(snapshot(old.game, old))
    if (old.publicHands) show(current => ({...current, publicHands:retainedHands(current.publicHands,view.publicHands)}))
    if (old.game?.players.some(p => !p.isGeneralPublic) && game.players.every(p => p.isGeneralPublic)) {
      show(current => ({ ...current, players: opening(game.players, fresh, view.viewerSeat), piles:undefined, publicHands:undefined }))
    }
    setPlaying(true)
    const aiSeats = new Set(game.players.filter(p => !p.isHuman).map(p => p.seat))
    const untimedOpening = entering && !shopping && !clock
    const sequence = liveSequence(animated, view.viewerSeat, local, {
      aiSeats, leadSeconds:untimedOpening && motion ? openingLead : 0, budgetSeconds:budget,
    })
    const start = () => {
      cancelPending.current = undefined
      if (motion && director) director.enqueue(sequence)
      else cancelPending.current = playStatic(sequence, present, settle)
    }
    if (untimedOpening && (cards || results)) cancelPending.current = onFirstFrame(start)
    else start()
  }, [view, game, motion, director, seat, openingLead])
  return { host, table, playing, failed, skipPlayback }
}
