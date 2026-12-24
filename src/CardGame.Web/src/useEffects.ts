import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { BattleDirector } from './effects'
import type { BattleCue, GameSnapshot, RoomConnection, RoomView } from './game/protocol'
import { api } from './transport'
import { impact, latestCard, opening, type VisibleTable } from './game/visible'
import { harvestSnapshot } from './game/harvest'
import { cardArt } from './art'
import type { Preferences } from './preferences'
import { soundNotice } from './battleFeedback'
import { useBattleSounds } from './useBattleSounds'

export function useDirector(seat: number, speed: number, onImpact: (cue: BattleCue, scrubbing: boolean, group?: BattleCue[]) => void, onIdle: () => void,
  onProgress?: (progress: number) => void, enabled = true) {
  const host = useRef<HTMLDivElement>(null)
  const [director, setDirector] = useState<BattleDirector>()
  const [failed, setFailed] = useState(false)
  const callbacks = useRef({ onImpact, onIdle, onProgress })
  useLayoutEffect(() => { callbacks.current = { onImpact, onIdle, onProgress } })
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
        getCenter: () => board.querySelector('[data-fx-center]'),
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

function snapshot(game: GameSnapshot, cues: BattleCue[]): VisibleTable {
  return { players: game.players, viewer: game.humanSeat, current: game.currentSeat, log: cues, lastCard: latestCard(cues),
    harvest: harvestSnapshot(game, cues),
    piles: {draw:game.drawPileCount, discard:game.discardPileCount} }
}

export function useLiveTable(view: RoomView, game: GameSnapshot, prefs: Preferences, seat?: RoomConnection | null, openingLead = 0) {
  const [table, show] = useState(() => snapshot(game, view.cues))
  const [playing, setPlaying] = useState(false)
  const previous = useRef(view)
  const session = useRef(0)
  const sounds = useBattleSounds(prefs, game)
  const deferred = useRef<ReturnType<typeof soundNotice>>(undefined)

  function settle() {
    sounds.current?.notify(deferred.current)
    deferred.current = undefined
    show(snapshot(game, view.cues))
    setPlaying(false)
  }

  const { host, director, failed } = useDirector(view.viewerSeat, 1, (cue, _, group) => {
    sounds.current?.play(cue)
    show(current => group
      ? group.reduce((state, fact) => impact(state, fact, game.players), current)
      : impact(current, cue, game.players))
  }, settle, undefined, prefs.effects)

  useEffect(() => {
    if (!director) return
    for (const p of table.players) {
      if (p.isGeneralPublic) director.preparePortrait(p.seat,p.generalName,(p.skills ?? []).map(s => s.name))
    }
  }, [director,table.players])

  useLayoutEffect(() => () => { session.current++ }, [])
  useLayoutEffect(() => {
    const old = previous.current
    previous.current = view
    const cursor = old.cues.at(-1)?.sequence ?? 0
    const through = view.cues.at(-1)?.sequence ?? 0
    const reset = old.room.id !== view.room.id || old.viewerSeat !== view.viewerSeat ||
      game.revision < (old.game?.revision ?? 0) || through < cursor
    if (reset) session.current++
    const fresh = reset || old === view ? [] : view.cues.filter(c => c.sequence > cursor)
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
    const notice = !reset && old !== view && sounds.current ? soundNotice(old, view) : undefined
    if (!document.hidden && animated.length) sounds.current?.prepare(animated, game, prefs)
    const local = game.pendingDecision?.playerSeat === view.viewerSeat
    // At the first deal the duel emblem takes the place of overlapping
    // passive tactic cut-ins. Real plays, damage and other effects still run.
    const entering = !!game.wushuang && old.game?.turnNumber === 0 && game.turnNumber === 1
    const firstDeal = entering &&
      animated.every(c => c.kind === 'Turn' || c.kind === 'Draw' ||
        c.kind === 'Skill' && c.skillId?.startsWith('wushuang:tactic-'))
    const immediate = reset || !prefs.effects || !director || document.hidden || firstDeal ||
      game.wushuang?.canShop || game.pendingDecision?.kind === 'SelectGeneral'
    if (immediate) {
      director?.clear()
      deferred.current = undefined
      if (reset || document.hidden) sounds.current?.stop()
      else if (animated.length || notice) sounds.current?.batch(animated, notice)
      show(snapshot(game, view.cues))
      setPlaying(false)
      return
    }
    if (old === view) return
    if (notice) deferred.current = notice
    else if (old.game?.pendingDecision && !game.pendingDecision) deferred.current = undefined
    if (!animated.length) {
      if (!playing || (local && old.game?.pendingDecision?.promptId.value !== game.pendingDecision?.promptId.value)) {
        if (playing) director.clear()
        settle()
      }
      return
    }

    // A newer authoritative batch supersedes any unfinished animation. Commit
    // its predecessor once before starting the new one, never queue behind it.
    if (playing && old.game) show(snapshot(old.game, old.cues))
    if (old.game?.players.some(p => !p.isGeneralPublic) && game.players.every(p => p.isGeneralPublic)) {
      show(current => ({ ...current, players: opening(game.players, fresh, view.viewerSeat), piles:undefined }))
    }
    setPlaying(true)
    director.enqueue(animated, local, entering ? openingLead : 0)
  }, [view, game, prefs.effects, director, seat, openingLead])
  return { host, table, playing, failed }
}
