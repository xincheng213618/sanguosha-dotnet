import type { BattleCue, CreateRoomRequest, GeneralChoice, JoinRoomResult, LanMode, RoomConnection, RoomEditRequest,
  RoomInput, RoomReply, RoomSummary, RoomView } from './game/protocol'

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

export interface CardText {
  kind: string
  displayName: string
  categoryName: string
  description: string
}

export async function request<T>(path: string, { body, token, method, revision }: {
  body?: unknown; token?: string; method?: string; revision?: string
} = {}): Promise<T> {
  const headers = new Headers()
  if (body) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', 'Bearer ' + token)
  if (revision) headers.set('If-Match', '"' + revision + '"')
  const response = await fetch('/api/' + path, {
    headers, method: method ?? (body ? 'POST' : 'GET'), body: JSON.stringify(body),
    signal: AbortSignal.timeout(body || /^(modes|gallery|custom|shanhe|tutorial)/.test(path) ? 60000 : 12000), cache: 'no-store',
  })
  if (!response.ok) {
    const payload = await response.json().catch(() => ({}))
    throw new ApiError(payload.error || '房间服务暂时不可用', response.status)
  }
  return response.status === 204 ? undefined as T : response.json()
}

// Share a single short-lived public deck catalogue between setup, the table
// and rules. Never cache seats, commands or mode-specific private information.
let lastDeck: { path:string; cards:Promise<CardText[]>; expires:number } | undefined
function modeCards(modeId:string, deckId?:string | null) {
  const path = 'modes/' + encodeURIComponent(modeId) + '/cards' + (deckId ? '?deckId=' + encodeURIComponent(deckId) : '')
  if (lastDeck?.path === path && lastDeck.expires > performance.now()) return lastDeck.cards
  const cards = request<CardText[]>(path)
  lastDeck = { path, cards, expires:performance.now() + 30000 }
  void cards.catch(() => { if (lastDeck?.cards === cards) lastDeck = undefined })
  return cards
}

export const api = {
  modes: () => request<LanMode[]>('modes'),
  generals: () => request<GeneralChoice[]>('generals'),
  modeGenerals: (modeId: string) => request<GeneralChoice[]>('modes/' + encodeURIComponent(modeId) + '/generals'),
  modeCards,
  cards: () => request<CardText[]>('cards'),
  rooms: () => request<RoomSummary[]>('rooms'),
  create: (body: CreateRoomRequest, quick: boolean) => request<JoinRoomResult>(quick ? 'rooms/quick' : 'rooms', { body }),
  join: (id: string, playerName: string) => request<JoinRoomResult>('rooms/' + id + '/join', { body: { playerName } }),
  view: ({roomId, token}: RoomConnection) => request<RoomView>('rooms/' + roomId, { token }),
  cues: ({roomId, token}: RoomConnection, after: number, through: number) =>
    request<BattleCue[]>('rooms/' + roomId + '/cues?after=' + after + '&through=' + through, { token }),
  edit: ({roomId, token}: RoomConnection, body: RoomEditRequest) => request<RoomReply>('rooms/' + roomId + '/edit', { body, token }),
  input: ({roomId, token}: RoomConnection, body: RoomInput) => request<RoomReply>('rooms/' + roomId + '/input', { body, token }),
  leave: ({roomId, token}: RoomConnection) => request<void>('rooms/' + roomId + '/member', { method: 'DELETE', token }),
}

export type LinkStatus = 'connecting' | 'live' | 'offline' | 'polling'

/** Only the owning tab's seat can receive this stream. HTTP fallback is read-only. */
export function watchSeat(connection: RoomConnection, receive: (view: RoomView) => void,
  status: (s: LinkStatus) => void, expired: (message: string) => void) {
  let closed = false
  let socket: WebSocket | undefined
  let reconnect = 0
  let retryAt = 0
  let checkAt = 0
  let checking = false
  let connected = false
  const url = new URL('/api/rooms/' + connection.roomId + '/stream', location.href)
  url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:'

  async function verify() {
    if (closed || checking) return
    checking = true
    try {
      const view = await api.view(connection)
      if (!closed) {
        receive(view)
        if (!connected) status('polling')
      }
    } catch (error) {
      if (!closed) {
        if (error instanceof ApiError && [401, 403, 404, 410].includes(error.status)) expired(error.message)
        else if (!connected) status('offline')
        else socket?.close()
      }
    } finally {
      checking = false
      if (!closed) {
        clearTimeout(checkAt)
        checkAt = window.setTimeout(verify, connected ? 30000 : 2200)
      }
    }
  }

  function open() {
    if (closed) return
    const ws = socket = new WebSocket(url)
    const timeout = window.setTimeout(() => { if (!connected) ws.close() }, 8000)
    ws.onopen = () => { if (!closed) ws.send(JSON.stringify({ token: connection.token })) }
    ws.onmessage = event => {
      if (closed || ws !== socket) return
      try {
        const v = JSON.parse(event.data) as RoomView | { error: string }
        if ('error' in v) { ws.close(); return }
        if (v.viewerSeat !== connection.seat || v.room.id !== connection.roomId) { ws.close(); return }
        reconnect = 0
        connected = true
        status('live')
        receive(v)
      } catch { ws.close() }
    }
    ws.onclose = () => {
      clearTimeout(timeout)
      if (closed || ws !== socket) return
      connected = false
      status('connecting')
      void verify()
      retryAt = window.setTimeout(open, Math.min(15000, 700 * (2 ** reconnect++)))
    }
  }

  function wake() {
    if (document.hidden) return
    if (socket?.readyState === WebSocket.CLOSED) { clearTimeout(retryAt); open() }
    void verify()
  }

  open()
  checkAt = window.setTimeout(verify, 1900)
  window.addEventListener('online', wake)
  document.addEventListener('visibilitychange', wake)
  return () => {
    closed = true
    clearTimeout(retryAt)
    clearTimeout(checkAt)
    socket?.close()
    window.removeEventListener('online', wake)
    document.removeEventListener('visibilitychange', wake)
  }
}
