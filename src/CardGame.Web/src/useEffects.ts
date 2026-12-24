import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { BattleDirector } from './effects'
import type { BattleCue, GameSnapshot, RoomView } from './game/protocol'
import { impact, latestCard, opening, type VisibleTable } from './game/visible'
import { cardArt } from './art'
import type { Preferences } from './preferences'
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

export function useLiveTable(view: RoomView, game: GameSnapshot, prefs: Preferences) {
  const [table, show] = useState(() => snapshot(game, view.cues))
  const [playing, setPlaying] = useState(false)
  const previous = useRef(view)
  const sequence = useRef(view.cues.at(-1)?.sequence ?? 0)
  const sounds = useBattleSounds(prefs.sounds)

  function settle() {
    show(snapshot(game, view.cues))
    setPlaying(false)
  }
  const { host, director, failed } = useDirector(view.viewerSeat, prefs.speed, cue => {
    sounds.current?.play(cue)
    show(current => impact(current, cue, game.players))
  }, settle, undefined, prefs.effects)

  useEffect(() => {
    if (!director) return
    for (const p of table.players) {
      if (p.isGeneralPublic) director.preparePortrait(p.seat,p.generalName,(p.skills ?? []).map(s => s.name))
    }
  }, [director,table.players])

  function skip() { sounds.current?.stop(); director?.clear(); settle() }

  useLayoutEffect(() => {
    const old = previous.current
    previous.current = view
    const batch = view.cues.filter(cue => cue.sequence > sequence.current)
    const gap = batch.length && batch[0].sequence !== sequence.current + 1
    sequence.current = view.cues.at(-1)?.sequence ?? sequence.current
    if (!prefs.effects || !director || gap || document.hidden) {
      director?.clear()
      if (!gap && !document.hidden && batch.length) sounds.current?.play(batch.at(-1)!)
      show(snapshot(game, view.cues))
      setPlaying(false)
      return
    }
    if (old === view) return
    if (!batch.length) {
      if (!playing) show(snapshot(game, view.cues))
      return
    }
    // On the transition from secret general selection to play, reveal portraits
    // for the first draw. Start health at its value before the first impact.
    if (old.game?.players.some(p => !p.isGeneralPublic) && game.players.every(p => p.isGeneralPublic)) {
      show(current => ({ ...current, players: opening(game.players,batch,view.viewerSeat), piles:undefined }))
    }
    setPlaying(true)
    director.enqueue(batch)
  }, [view, game, prefs.effects, director, playing])
  return { host, table, playing, skip, failed }
}
