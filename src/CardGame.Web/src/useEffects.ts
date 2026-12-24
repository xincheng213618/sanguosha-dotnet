import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { BattleDirector } from './effects'
import type { BattleCue, GameSnapshot, RoomConnection, RoomView } from './game/protocol'
import { api } from './transport'
import { impact, latestCard, opening, type VisibleTable } from './game/visible'
import { cardArt } from './art'
import type { Preferences } from './preferences'
import { soundNotice } from './battleFeedback'
import { useBattleSounds } from './useBattleSounds'

export function useDirector(seat: number, speed: number, onImpact: (cue: BattleCue, scrubbing: boolean) => void, onIdle: () => void,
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
        onImpact: (cue, scrubbing) => callbacks.current.onImpact(cue, scrubbing),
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
  return { players: game.players, current: game.currentSeat, log: cues, lastCard: latestCard(cues),
    piles: {draw:game.drawPileCount, discard:game.discardPileCount} }
}

export function useLiveTable(view: RoomView, game: GameSnapshot, prefs: Preferences, seat?: RoomConnection | null) {
  const [table, show] = useState(() => snapshot(game, view.cues))
  const [playing, setPlaying] = useState(false)
  const [pace, setPace] = useState<'normal' | 'paused' | 'fast'>('normal')
  const recovering = useRef<RoomView | null>(null)
  const previous = useRef(view)
  const sequence = useRef(view.cues.at(-1)?.sequence ?? 0)
  const sounds = useBattleSounds(prefs, game)
  const deferred = useRef<ReturnType<typeof soundNotice>>(undefined)

  function settle() {
    if (recovering.current) return
    sounds.current?.notify(deferred.current)
    deferred.current = undefined
    show(snapshot(game, view.cues))
    setPlaying(false)
    setPace('normal')
  }
  const speed = pace === 'paused' ? 0 : pace === 'fast' ? 4 : prefs.speed
  const { host, director, failed } = useDirector(view.viewerSeat, speed, cue => {
    sounds.current?.play(cue)
    show(current => impact(current, cue, game.players))
  }, settle, undefined, prefs.effects)

  useEffect(() => {
    if (!director) return
    for (const p of table.players) {
      if (p.isGeneralPublic) director.preparePortrait(p.seat,p.generalName,(p.skills ?? []).map(s => s.name))
    }
  }, [director,table.players])

  function skip() {
    recovering.current = null
    sequence.current = view.cues.at(-1)?.sequence ?? sequence.current
    previous.current = view
    deferred.current = undefined
    sounds.current?.stop()
    director?.clear()
    settle()
  }

  function step() {
    setPace('paused')
    director?.step()
  }

  useLayoutEffect(() => {
    const old = previous.current
    const cursor = sequence.current
    const fresh = view.cues.filter(cue => cue.sequence > cursor)
    const gap = fresh.length > 0 && fresh[0].sequence !== cursor + 1
    if (gap && seat && prefs.effects && director && !game.wushuang?.canShop && !document.hidden) {
      // Keep the pre-impact table on screen while fetching only the missing
      // public facts. A later version, Skip, or unmount cancels this delivery.
      recovering.current = view
      setPlaying(true)
      const through = fresh[0].sequence - 1
      let active = true
      const complete = (prefix: BattleCue[]) => {
        if (!active || recovering.current !== view) return
        recovering.current = null
        const ok = prefix.length === through - cursor && prefix.every((c,i) => c.sequence === cursor + i + 1)
        deliver(ok ? [...prefix, ...fresh] : fresh, !ok)
      }
      void api.cues(seat, cursor, through).then(complete, () => complete([]))
      return () => {
        active = false
        if (recovering.current === view) recovering.current = null
      }
    }
    deliver(fresh, gap)

    function deliver(batch: BattleCue[], missing: boolean) {
      previous.current = view
      sequence.current = view.cues.at(-1)?.sequence ?? cursor
      const notice = old !== view && sounds.current ? soundNotice(old, view) : undefined
      if (!missing && !document.hidden && batch.length) sounds.current?.prepare(batch, game, prefs)
      if (!prefs.effects || !director || missing || document.hidden) {
        director?.clear()
        deferred.current = undefined
        if (missing || document.hidden) sounds.current?.stop()
        else if (batch.length || notice) sounds.current?.batch(batch, notice)
        show(snapshot(game, view.cues))
        setPlaying(false)
        setPace('normal')
        return
      }
      if (old === view) return
      if (notice) {
        if (playing || batch.length) deferred.current = notice
        else sounds.current?.notify(notice)
      } else if (old.game?.pendingDecision && !game.pendingDecision) deferred.current = undefined
      if (!batch.length) {
        if (!playing) show(snapshot(game, view.cues))
        return
      }
      // Reveal the chosen portraits for the first draw, with pre-impact HP.
      if (old.game?.players.some(p => !p.isGeneralPublic) && game.players.every(p => p.isGeneralPublic)) {
        show(current => ({ ...current, players: opening(game.players,batch,view.viewerSeat), piles:undefined }))
      }
      setPlaying(true)
      director.enqueue(batch)
    }
  }, [view, game, prefs.effects, director, seat])
  return { host, table, playing, skip, failed, pace, setPace, step }
}
