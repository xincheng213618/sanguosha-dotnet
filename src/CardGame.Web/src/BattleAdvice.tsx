import { useEffect, useState } from 'react'
import { Lightbulb } from 'lucide-react'
import { Modal } from './Controls'
import { request } from './transport'
import type { RoomConnection } from './game/protocol'

interface PlayAdvice {
  revision: number
  action: string
  selection: string
  reason: string
}

export function BattleAdvice({seat, revision, disabled}: {
  seat: RoomConnection; revision: number; disabled: boolean
}) {
  const [open, show] = useState(false)
  const [advice, setAdvice] = useState<PlayAdvice>()
  const [error, fail] = useState('')
  const {roomId,token} = seat
  useEffect(() => {
    if (!open || advice?.revision === revision) return
    let current = true
    request<PlayAdvice>('rooms/' + roomId + '/advice',{token})
      .then(value => {
        if (!current) return
        if (value.revision === revision) setAdvice(value)
        else fail('出牌环境已变化，请重新查看建议。')
      }).catch(e => {
        if (current) fail(e instanceof Error ? e.message : '未能取得当前出牌建议。')
      })
    return () => { current = false }
  }, [open, advice, roomId, token, revision])
  return <>
    <button className="icon advice" title="出牌建议" aria-label="出牌建议" disabled={disabled}
      onClick={() => { fail(''); show(true) }}><Lightbulb/></button>
    {open && <Modal title="出牌建议" close={() => show(false)}>
      {error ? <p className="problem">{error}</p> : advice?.revision === revision ?
        <div className="advisor">
          <h3>{advice.action}</h3>
          {advice.selection && <p>{advice.selection}</p>}
          {advice.reason && <p>{advice.reason}</p>}
        </div> : <p role="status">正在查看当前可用的牌和目标…</p>}
      <button className="secondary wide" onClick={() => show(false)}>返回牌桌</button>
    </Modal>}
  </>
}
