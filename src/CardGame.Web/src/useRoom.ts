import { useCallback, useEffect, useRef, useState } from 'react'
import type { CreateRoomRequest, JoinRoomResult, RoomConnection, RoomEditRequest, RoomInput, RoomView } from './game/protocol'
import { api, ApiError, watchSeat, type LinkStatus } from './transport'

const sessionKey = 'card.seat'
function restore(): RoomConnection | null {
  try {
    const seat = JSON.parse(sessionStorage.getItem(sessionKey) ?? 'null')
    if (/^\d{6}$/.test(seat?.roomId) && /^[0-9a-f]{64}$/i.test(seat.token) && Number.isInteger(seat.seat)) return seat
  } catch { /* Storage can be unavailable in private windows. */ }
  return null
}

export function setRoomLink(roomId?: string) {
  const url = new URL(location.href)
  url.searchParams.delete('room')
  if (roomId) url.searchParams.set('room', roomId)
  history.replaceState(null, '', url)
}

export function useRoom() {
  const [connection, setConnection] = useState(restore)
  const [view, setView] = useState<RoomView | null>(null)
  const [status, setStatus] = useState<LinkStatus>('connecting')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [uncertain, setUncertain] = useState<RoomInput | null>(null)
  const owner = useRef(connection)
  const locked = useRef(false)
  const unsubscribe = useRef<() => void>(() => {})
  const [generation, retry] = useState(0)

  const disconnect = useCallback((message = '') => {
    owner.current = null
    setConnection(null)
    setView(null)
    setUncertain(null)
    setError(message)
    try { sessionStorage.removeItem(sessionKey) } catch { /* memory only */ }
    setRoomLink()
  }, [])

  const receive = useCallback((incoming: RoomView) => {
    if (incoming.room.id !== owner.current?.roomId || incoming.viewerSeat !== owner.current.seat) return
    setView(current => !current || incoming.version > current.version ? incoming : current)
    setUncertain(input => input && incoming.game && incoming.game.revision > input.expectedRevision ? null : input)
  }, [])

  useEffect(() => {
    if (!connection) return
    setStatus('connecting')
    unsubscribe.current = watchSeat(connection, receive, setStatus, msg => {
      if (owner.current === connection) disconnect(msg)
    })
    return unsubscribe.current
  }, [connection, disconnect, receive, generation])

  async function run(fn: () => Promise<void>) {
    if (locked.current) return
    locked.current = true
    setBusy(true)
    setError('')
    try {
      await fn()
    } catch (e) {
      setError(e instanceof ApiError ? e.message : '暂时无法连接服务器，请检查网络后重试。')
    } finally {
      locked.current = false
      setBusy(false)
    }
  }

  function enter(join: () => Promise<JoinRoomResult>, replace?: RoomConnection) {
    return run(async () => {
      const result = await join()
      if (replace && owner.current !== replace) {
        await api.leave(result.connection)
        return
      }
      if (replace) unsubscribe.current()
      owner.current = result.connection
      try { sessionStorage.setItem(sessionKey, JSON.stringify(result.connection)) }
      catch { setError('此浏览器禁用了会话存储，刷新后将无法恢复座位。') }
      setRoomLink(result.connection.roomId)
      setConnection(result.connection)
      setView(result.view)
      setUncertain(null)
      // A different starting identity is a fresh quick match with its own
      // credentials. Never reuse inputs or the previous private draft.
      if (replace) {
        try { await api.leave(replace) }
        catch (e) {
          if (!(e instanceof ApiError && [401,404,410].includes(e.status)))
            setError('已切换身份。原选将房间暂时无法关闭，空闲后将由服务端回收。')
        }
      }
    })
  }

  function send(command: RoomEditRequest | RoomInput) {
    const seat = owner.current
    if (!seat) return
    return run(async () => {
      try {
        const reply = 'requestId' in command ? await api.input(seat, command) : await api.edit(seat, command)
        if (owner.current !== seat) return
        receive(reply.view)
        setUncertain(null)
        if (!reply.accepted) setError(reply.error || '操作未完成，请重新选择。')
      } catch (e) {
        if (owner.current !== seat) return
        if ('requestId' in command && (!(e instanceof ApiError) || e.status >= 500)) {
          setUncertain(command)
          try { receive(await api.view(seat)) } catch { /* Keep the exact original request for a manual retry. */ }
          return
        }
        throw e
      }
    })
  }
  return {
    connection, view, status, busy, error, uncertain,
    dismiss: () => setError(''),
    forget: () => disconnect(),
    submit: send,
    create: (body: CreateRoomRequest, quick = false) => enter(() => api.create(body, quick)),
    changeRole: (humanRole?: CreateRoomRequest['humanRole']) => {
      const setup = view?.quickIdentity
      if (setup && connection && !uncertain)
        return enter(() => api.create({...setup, humanRole}, true), connection)
    },
    join: (id: string, name: string) => enter(() => api.join(id, name)),
    edit: (operation: RoomEditRequest['operation'], seat?: number, ready?: boolean) =>
      view && send({ operation, seat, ready, expectedVersion: view.version }),
    leave: () => run(async () => {
      // A successful DELETE invalidates both the stream and fallback credentials.
      // Stop watching first so the close event cannot trigger a stale seat read.
      unsubscribe.current()
      try {
        if (connection) await api.leave(connection)
      } catch (e) {
        if (!(e instanceof ApiError && [401, 404, 410].includes(e.status))) {
          retry(n => n + 1)
          throw e
        }
      }
      disconnect()
    }),
  }
}

export type RoomSession = ReturnType<typeof useRoom>
