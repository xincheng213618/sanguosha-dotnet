import { useEffect, useLayoutEffect, useState } from 'react'
import type { RoomView } from './game/protocol'

// The room owns timeouts. Anchor each server reading to the local monotonic
// clock, even when an animation or a shop preview hides the normal prompt.
export function useDecisionClock(view: RoomView) {
  const clock = view.room.phase === 'Playing' && view.room.humans >= 2 ? view.decisionClock : null
  const id = clock && [view.room.id, view.viewerSeat, clock.windowId].join('/')
  const [anchor, setAnchor] = useState<{ id: string; end: number }>()
  useLayoutEffect(() => {
    if (!id || !clock) {
      setAnchor(undefined)
      return
    }
    const end = performance.now() + clock.remainingMilliseconds + clock.delayMilliseconds
    setAnchor(old => old?.id === id && old.end <= end ? old : { id, end })
  }, [clock, id])
  if (!clock || !anchor || id !== anchor.id || clock.durationMilliseconds <= 0) return null
  return <DecisionClock key={id} end={anchor.end} duration={clock.durationMilliseconds}
    own={clock.seat === view.viewerSeat}/>
}

function DecisionClock({end, duration, own}: {end:number; duration:number; own:boolean}) {
  const [now, sample] = useState(() => performance.now())
  useEffect(() => {
    let timer: number
    function tick() {
      clearTimeout(timer)
      const time = performance.now()
      sample(time)
      if (!document.hidden && time < end) timer = window.setTimeout(tick, Math.min(200, end - time))
    }
    tick()
    document.addEventListener('visibilitychange',tick)
    return () => {
      clearTimeout(timer)
      document.removeEventListener('visibilitychange',tick)
    }
  }, [end])
  const left = Math.min(duration, Math.max(0, end - now))
  const seconds = Math.ceil(left / 1000)
  return <span className="decision-clock" role="timer" data-urgent={seconds <= 5 || undefined}
    aria-label={own ? '你的操作剩余时间' : '其他玩家操作剩余时间'}>
    <span className="ws-time-track" aria-hidden="true"><i style={{transform:'scaleX(' + left / duration + ')'}}/></span>
    <b>{seconds} 秒</b>
  </span>
}
