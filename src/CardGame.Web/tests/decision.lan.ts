// Explicit integration check from CardGame.Web:
// node --import tsx tests/decision.lan.ts <CardGame.Server.dll> [identity:lan-military-8] [8]
// Always use a private server with fresh in-memory rooms. No running URL is accepted.
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { realpathSync } from 'node:fs'
import { basename } from 'node:path'
import { createInterface } from 'node:readline'
import { projectDecision, type Draft } from '../src/game/decision.ts'
import type { JoinRoomResult, LanAction, LanMode, RoomConnection, RoomInput, RoomReply, RoomView } from '../src/game/protocol.ts'

// Select published physical cards and targets before using an explicit menu
// option. That exercises the client controls even if the server would accept
// the opaque ID alone.
function prepare(view: RoomView, action: LanAction): RoomInput | null {
  let model = projectDecision(view)
  const pick = (draft: Draft) => { model = projectDecision(view, draft) }
  if (action.kind === 'DiscardCards') {
    assert.equal(model.state.selectedAction, action)
  } else if (action === model.state.endAction || model.state.options.includes(action) &&
      (!action.fixedCardIds.length || !action.fixedCardIds.every(id => model.state.availableCards.includes(id)))) {
    pick(model.selectAction(action.id))
  } else {
    for (const id of action.fixedCardIds) {
      assert(model.state.availableCards.includes(id), 'Missing source card for ' + action.kind)
      pick(model.selectCard(id))
    }
    for (const seat of action.fixedTargetSeats) {
      if (model.state.selectedTargets.includes(seat)) continue
      assert(model.state.availableTargets.includes(seat), 'Missing target for ' + action.kind)
      pick(model.selectTarget(seat))
    }
    if (model.state.selectedAction !== action && model.state.options.includes(action))
      pick(model.selectAction(action.id))
  }
  assert.equal(model.state.selectedAction?.id, action.id, 'Unreachable action ' + action.kind)
  // The probe is deliberately greedy. Leave complex optional costs for another
  // move if the first legal prefix does not complete them.
  while (!model.state.canConfirm) {
    const { availableCards, selectedCards, availableTargets, selectedTargets } = model.state
    const card = availableCards.find(id => !selectedCards.includes(id))
    const target = availableTargets.find(seat => !selectedTargets.includes(seat))
    if (card !== undefined && selectedCards.length < action.minCards) pick(model.selectCard(card))
    else if (target !== undefined && selectedTargets.length < action.minTargets) pick(model.selectTarget(target))
    else return null
  }
  return model.input()
}

function checkSeat(view: RoomView, connection: RoomConnection) {
  assert.equal(view.room.id, connection.roomId)
  assert.equal(view.viewerSeat, connection.seat)
  const { game, actions } = view
  assert(game)
  assert.equal(game.seed, null, 'The setup seed is private')
  for (const p of game.players) {
    if (p.seat === connection.seat) continue
    if (!p.isRoleRevealed) assert.equal(p.role, null, 'Unexpected identity disclosure')
    if (!p.viewerCanUseHand) assert(p.hand.every(c => c.publicHandOwnerSeat === p.seat), 'Unexpected private hand')
  }
  const prompt = game.pendingDecision
  if (prompt) {
    assert.equal(prompt.playerSeat, connection.seat)
    assert.equal(prompt.revision, game.revision)
    if (prompt.kind === 'SelectGeneral')
      assert.deepEqual(actions.map(a => a.general?.id), prompt.validContentIds)
  } else assert.equal(actions.length, 0, 'Another seat received commands')
}

function priority(action: LanAction) {
  if (action.general?.skills.some(s => s.id === 'classic:guanxing')) return -1
  if (action.general?.skills.some(s => ['classic:zhiheng', 'classic:lijian', 'classic:fanjian',
    'classic:qingnang', 'classic:rende'].includes(s.id ?? ''))) return 0
  if (action.kind === 'EndPlay') return 4
  if (action.isDecline) return 3
  if (action.kind === 'UseProgramSkill' || action.kind === 'UseEquipmentEffect') return 0
  if (action.kind === 'Choice' && !action.fixedCardIds.length) return 2
  return 1
}

async function request<T>(url: string, seat?: RoomConnection, body?: unknown): Promise<T> {
  const response = await fetch(url, {
    method: body ? 'POST' : 'GET', body: JSON.stringify(body), signal: AbortSignal.timeout(45000),
    headers: { 'Content-Type': 'application/json', ...(seat && { Authorization: 'Bearer ' + seat.token }) },
  })
  assert(response.ok, 'Room API returned ' + response.status)
  return response.json()
}

async function play(origin: string, mode: LanMode, count: number) {
  assert(Number.isInteger(count) && count >= 2 && count <= mode.playerCount, 'Invalid human seat count')
  const host = await request<JoinRoomResult>(origin + '/api/rooms', undefined,
    { name: 'Probe', playerName: 'Host', modeId: mode.id })
  const room = origin + '/api/rooms/' + host.connection.roomId
  const seats = [host.connection]
  let view = host.view
  async function edit(seat: RoomConnection, operation: string) {
    const reply = await request<RoomReply>(room + '/edit', seat, { expectedVersion: view.version, operation, ready: true })
    assert(reply.accepted, reply.error ?? 'Room edit failed')
    view = reply.view
  }
  for (let i = 1; i < count; i++) {
    const guest = await request<JoinRoomResult>(room + '/join', undefined, { playerName: 'Player' + i })
    seats.push(guest.connection)
    view = guest.view
    await edit(guest.connection, 'ready')
  }
  if (count < mode.playerCount) await edit(host.connection, 'ai:fill')
  await edit(host.connection, 'start')

  const commands = Array<number>(seats.length).fill(0)
  const kinds = new Set<string>()
  const skills = new Set<string>()
  for (let step = 0; step < 1000; step++) {
    const views = await Promise.all(seats.map(s => request<RoomView>(room, s)))
    views.forEach((v, i) => {
      assert.equal(v.version, view.version)
      checkSeat(v, seats[i])
    })
    if (view.room.phase === 'Completed') {
      assert(commands.every(n => n > 0))
      assert(views.every(v => v.game?.winner === view.game?.winner))
      console.log(mode.id, { winner: view.game?.winner, commands, prompts: [...kinds], skills: [...skills] })
      return
    }
    assert.equal(view.room.phase, 'Playing')
    const actor = views.find(v => projectDecision(v).state.prompt)
    assert(actor, 'No human decision available')
    const prompt = actor.game!.pendingDecision!
    kinds.add(prompt.kind)
    const choices = [...actor.actions].sort((a, b) => priority(a) - priority(b))
    const order = projectDecision(actor).state.deckOrder
    if (order?.finishTop && order.top.length >= 2)
      choices.unshift(...choices.splice(choices.indexOf(order.finishTop), 1))
    const input = choices.map(action => prepare(actor, action)).find(command => command !== null)
    assert(input, 'No usable action for ' + prompt.kind)
    const chosen = choices.find(a => a.id === input.actionId)
    if (chosen?.skillId) skills.add(chosen.skillId)
    const reply = await request<RoomReply>(room + '/input', seats[actor.viewerSeat], input)
    assert(reply.accepted, reply.error ?? 'Command rejected')
    commands[actor.viewerSeat]++
    view = reply.view
  }
  assert.fail('Game did not terminate within 1000 human decisions')
}

const [, , path, modeId, count = '2'] = process.argv
assert(path, 'Pass the path of a built CardGame.Server.dll')
const dll = realpathSync(path)
assert.equal(basename(dll), 'CardGame.Server.dll')
const child = spawn('dotnet', [dll, '--urls', 'http://127.0.0.1:0'], {
  cwd: new URL('../../../', import.meta.url), windowsHide: true, stdio: ['ignore', 'pipe', 'inherit'],
  env: { ...process.env, Logging__LogLevel__Default: 'Warning', 'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information' },
})
const closed = once(child, 'close')
const stop = () => { if (child.exitCode === null && !child.killed) child.kill() }
process.once('SIGINT', stop)
process.once('SIGTERM', stop)
try {
  const origin = await new Promise<string>((resolve, reject) => {
    const timeout = setTimeout(() => reject(Error('Server startup timed out')), 30000)
    createInterface({ input: child.stdout }).on('line', line => {
      const url = line.match(/http:\/\/127\.0\.0\.1:\d+/)?.[0]
      if (url) { clearTimeout(timeout); resolve(url) }
    })
    closed.then(() => { clearTimeout(timeout); reject(Error('Server stopped before listening')) }, reject)
  })
  const modes = await request<LanMode[]>(origin + '/api/modes')
  const selected = modes.filter(m => !modeId || m.id === modeId)
  assert(selected.length, 'No matching LAN modes')
  for (const mode of selected) await play(origin, mode, Number(count))
} finally {
  stop()
  await closed
}
