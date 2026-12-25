// Explicit integration check from CardGame.Web:
// node --import tsx tests/decision.lan.ts <CardGame.Server.dll> [identity:lan-military-8] [8]
// Select one or more explicit mode ids, groups (group:guandu) or categories
// (category:national,category:team). A single human always uses the quick path.
// Always use a private server with fresh in-memory rooms. No running URL is accepted.
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { realpathSync } from 'node:fs'
import { basename } from 'node:path'
import { createInterface } from 'node:readline'
import { projectDecision, type Draft } from '../src/game/decision.ts'
import { handSlotCount } from '../src/game/selection.ts'
import { parseHistory } from '../src/history.ts'
import type { JoinRoomResult, LanAction, LanMode, RoomConnection, RoomInput, RoomReply, RoomView } from '../src/game/protocol.ts'

// Select published physical cards and targets before using an explicit menu
// option. That exercises the client controls even if the server would accept
// the opaque ID alone.
function prepare(view: RoomView, action: LanAction): RoomInput | null {
  let model = projectDecision(view)
  if (model.state.shopActions.includes(action)) return model.shopInput(action.id)
  if (model.state.bagua && !model.state.actions.includes(action)) return null
  const pick = (draft: Draft) => { model = projectDecision(view, draft) }
  if (model.state.spear?.ids.has(action.id)) pick(model.toggleSpear())
  if (action.skillId && model.state.railSkills.has(action.skillId) && !model.state.options.includes(action))
    pick(model.selectSkill(action.skillId))
  if (action.kind === 'UseProgramSkill' && !model.state.selectedAction &&
      !model.state.options.includes(action) && action.minCards) {
    // Material-driven conversions choose the output only after the hand or
    // equipment payment. Use the advertised set just as the card buttons do.
    while (model.state.selectedCards.length < action.minCards) {
      const id = action.cardIds?.find(id => !model.state.selectedCards.includes(id) &&
        model.state.availableCards.includes(id))
      if (id == null) return null
      pick(model.selectCard(id))
    }
  }
  if (action.kind === 'UseEquipmentEffect' && !model.state.options.includes(action)) {
    const me = view.game!.players.find(p => p.seat === view.viewerSeat)!
    assert(me.equipment.some(card => card.kind === action.equipmentKind), 'Missing equipment activation')
    pick(model.selectAction(action.id))
  } else if (action.kind === 'DiscardCards') {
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
  if (handSlotCount(view.game,action)) {
    assert(model.state.options.includes(action), 'Missing private hand slot picker for ' + action.kind)
    return model.input(0)
  }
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
  if (game.modeKind === 'NationalWarLite') assert.equal(view.printedFactions, undefined)
  for (const id of Object.keys(view.printedFactions ?? {})) {
    assert(game.players.some(p => !p.identityConcealed && p.isGeneralPublic && p.generalId === id),
      'A nameplate must not identify a concealed general')
  }
  for (const p of game.players) {
    if (p.seat === connection.seat) continue
    if (!p.isRoleRevealed) assert.equal(p.role, null, 'Unexpected identity disclosure')
    if (!p.viewerCanUseHand) assert(p.hand.every(c => c.publicHandOwnerSeat === p.seat), 'Unexpected private hand')
    if (game.modeKind === 'NationalWarLite') {
      if (!p.isFactionRevealed) assert(!p.factionId, 'Hidden faction disclosed')
      if (!p.isGeneralPublic) {
        assert(!p.generalId && !p.portraitKey, 'Hidden primary general disclosed')
        assert(!p.skills?.length, 'Hidden primary skills disclosed')
      }
      if (!p.isSecondaryGeneralPublic) {
        assert(!p.secondaryGeneralId && !p.secondaryGeneralName && !p.secondaryPortraitKey, 'Hidden secondary general disclosed')
        assert(!p.secondarySkills?.length, 'Hidden secondary skills disclosed')
      }
    }
  }
  const prompt = game.pendingDecision
  if (prompt) {
    assert.equal(prompt.playerSeat, connection.seat)
    assert.equal(prompt.revision, game.revision)
    if (prompt.kind === 'SelectGeneral')
      assert.deepEqual(actions.filter(a => a.general).map(a => a.general!.id), prompt.validContentIds)
  } else assert.equal(actions.length, 0, 'Another seat received commands')
}

const hostile = new Set(['Slash','FireSlash','ThunderSlash','ColdSlash','Duel','FireAttack','Snatch','Dismantlement'])
function priority(action: LanAction, view: RoomView) {
  if (action.kind === 'FinishWushuangShop' || action.kind === 'RevealGeneral') return -2
  if (action.kind === 'Choice') {
    if (/^确认|^完成/.test(action.label)) return -1
    if (/^取消|^撤销|^重选|^重新选择/.test(action.label)) return 5
  }
  // A fixed first legal target is often the next human ally. Keep the probe
  // moving towards a terminal result using only this seat's public team data.
  const game=view.game!
  if (game.modeKind==='Team' && game.pendingDecision?.kind==='PlayCard' && action.fixedTargetSeats.length) {
    const me=game.players[view.viewerSeat]
    const kind=action.playedCardKind ?? me.hand.find(c=>c.id===action.fixedCardIds[0])?.kind
    if (me.teamId && kind && hostile.has(kind)) {
      if (action.fixedTargetSeats.some(seat=>game.players[seat].teamId===me.teamId)) return 6
      return -1
    }
  }
  if (action.kind === 'RequestGeneralRoster') return 5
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
    method: body ? 'POST' : 'GET', body: JSON.stringify(body), signal: AbortSignal.timeout(120000),
    headers: { 'Content-Type': 'application/json', ...(seat && { Authorization: 'Bearer ' + seat.token }) },
  })
  assert(response.ok, 'Room API returned ' + response.status)
  return response.json()
}

async function play(origin: string, mode: LanMode, count: number) {
  console.log('Starting', mode.id, 'with', count, 'human seats')
  const capacity = mode.humanSeatSlots?.length ?? mode.playerCount
  assert(Number.isInteger(count) && count >= 1 && count <= capacity && (count === 1 || mode.multiplayer),
    'Invalid human seat count')
  const host = await request<JoinRoomResult>(origin + '/api/rooms' + (count === 1 ? '/quick' : ''), undefined,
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
  if (count > 1) {
    if (mode.humanSeatSlots) {
      assert.deepEqual(view.seats.filter(s=>!s.fixedAi).map(s=>s.seat), mode.humanSeatSlots)
      assert(view.seats.filter(s=>s.fixedAi).every(s=>s.kind==='Ai' && s.ready))
      assert.deepEqual(seats.map(s=>s.seat),mode.humanSeatSlots.slice(0,count))
    }
    if (count < capacity) await edit(host.connection, 'ai:fill')
    await edit(host.connection, 'start')
  }

  const commands = Array<number>(seats.length).fill(0)
  const adviceSeen = new Set<number>()
  const kinds = new Set<string>()
  const skills = new Set<string>()
  const chosenAt = new Map<string, Map<string,number>>()
  let turn = -1
  const tail: string[]=[]
  for (let step = 0; step < 1000; step++) {
    const views = count === 1 ? [view] : await Promise.all(seats.map(s => request<RoomView>(room, s)))
    views.forEach((v, i) => {
      assert.equal(v.version, view.version)
      checkSeat(v, seats[i])
    })
    if (view.room.phase === 'Completed') {
      assert(commands.every(n => n > 0))
      const through = view.cues.at(-1)?.sequence ?? 0
      const after = Math.max(0, through - 200)
      const path = room + '/cues?after=' + after + '&through=' + through
      const feed = await request<RoomView['cues']>(path, seats[0])
      assert.equal(feed.length, through - after)
      assert(feed.every((cue, n) => cue.sequence === after + n + 1 && cue.kind !== 'ResponseWindow'))
      assert.deepEqual(feed.slice(-64), view.cues, 'Live tail must equal the end of the public history')
      if (seats.length > 1) assert.deepEqual(await request(path, seats[1]), feed, 'Public replay must not contain seat-private facts')
      assert.equal((await fetch(path)).status, 401, 'A room number cannot read its cues')
      assert(views.every(v => v.game?.winner === view.game?.winner))
      assert(views.every(v => v.summary && v.actions.length === 0), 'Missing per-seat settlement')
      assert.equal(new Set(views.map(v => v.summary!.id)).size, seats.length, 'Two seats shared one history id')
      for (const v of views) {
        const entry = parseHistory(v.summary)
        assert(entry, 'Finished match cannot be saved in browser history')
        assert.equal(entry.summary.players.find(p => p.isHuman)?.seat, v.viewerSeat, 'Incorrect history owner')
        assert.equal(entry.summary.players.length, v.game!.players.length, 'A seat disappeared from settlement')
        if (v.game!.modeKind === 'NationalWarLite' && v.game!.winnerFactionId)
          assert.equal(entry.outcome, v.game!.players[v.viewerSeat].factionId === v.game!.winnerFactionId ? 'Win' : 'Loss')
        if (mode.id === 'team:standard-2v2' && v.game!.winnerTeamId)
          assert.equal(entry.outcome, v.game!.players[v.viewerSeat].teamId === v.game!.winnerTeamId ? 'Win' : 'Loss')
      }
      console.log(mode.id, { winner: view.game?.winner, commands, prompts: [...kinds], skills: [...skills] })
      return
    }
    assert.equal(view.room.phase, 'Playing')
    const index = views.findIndex(v => projectDecision(v).state.prompt)
    assert(index >= 0, 'No human decision available')
    const actor = views[index]
    const prompt = actor.game!.pendingDecision!
    if (prompt.kind === 'PlayCard' && !adviceSeen.has(actor.viewerSeat)) {
      const suggestion = await request<{ revision: number, action: string }>(room + '/advice', seats[index])
      assert.equal(suggestion.revision, prompt.revision)
      assert(suggestion.action.length > 0)
      adviceSeen.add(actor.viewerSeat)
    }
    kinds.add(prompt.kind)
    // Human menus permit undo and reselection. If a choice brings us back to
    // the same menu this turn, explore its other answers before repeating it.
    if (actor.game!.turnNumber!==turn) { turn=actor.game!.turnNumber; chosenAt.clear() }
    const signature=JSON.stringify([index,actor.game!.phase,prompt.kind,prompt.participantFrameId,
      actor.actions.map(a=>a.id)])
    const tried=chosenAt.get(signature) ?? new Map<string,number>()
    const choices = [...actor.actions].sort((a,b)=>
      (tried.get(a.id) ?? 0) - (tried.get(b.id) ?? 0) || priority(a,actor) - priority(b,actor))
    const order = projectDecision(actor).state.deckOrder
    if (order?.finishTop && order.top.length >= 2)
      choices.unshift(...choices.splice(choices.indexOf(order.finishTop), 1))
    const input = choices.map(action => prepare(actor, action)).find(command => command !== null)
    assert(input, 'No usable action for ' + prompt.kind)
    const chosen = choices.find(a => a.id === input.actionId)
    tried.set(input.actionId, (tried.get(input.actionId) ?? 0)+1)
    chosenAt.set(signature,tried)
    if (step && step % 100 === 0) console.log('Progress', mode.id, step, 'turn', turn, prompt.kind)
    tail.push([turn,actor.viewerSeat,prompt.kind,input.actionId].join('/'))
    if(tail.length>6) tail.shift()
    if (chosen?.skillId) skills.add(chosen.skillId)
    const reply = await request<RoomReply>(room + '/input', seats[index], input)
    assert(reply.accepted, reply.error ?? 'Command rejected')
    commands[index]++
    view = reply.view
  }
  assert.fail('Game did not terminate within 1000 human decisions. Turn '+view.game!.turnNumber+
    ', phase '+view.game!.phase+', recent decisions '+tail.join(', '))
}

const [, , path, modesToRun = 'identity:lan-military-8', count] = process.argv
assert(path, 'Pass the path of a built CardGame.Server.dll')
const dll = realpathSync(path)
assert.equal(basename(dll), 'CardGame.Server.dll')
const child = spawn('dotnet', [dll, '--urls', 'http://127.0.0.1:0'], {
  cwd: new URL('../../CardGame.Server/', import.meta.url), windowsHide: true, stdio: ['ignore', 'pipe', 'inherit'],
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
      else if (!line.startsWith('info:')) console.error(line)
    })
    closed.then(() => { clearTimeout(timeout); reject(Error('Server stopped before listening')) }, reject)
  })
  const modes = await request<LanMode[]>(origin + '/api/modes')
  const selected = new Set<LanMode>()
  for (const filter of modesToRun.split(',')) {
    const matches = modes.filter(m => [m.id, 'group:' + m.groupId, 'category:' + m.category].includes(filter))
    assert(matches.length, 'No matching mode for ' + filter)
    for (const mode of matches) selected.add(mode)
  }
  const failures: string[] = []
  for (const mode of selected) {
    try { await play(origin, mode, count ? Number(count) : mode.multiplayer ? 2 : 1) }
    catch (error) { failures.push(mode.id); console.error(mode.id, error) }
  }
  assert.equal(failures.length, 0, 'Failed: ' + failures.join(', '))
} finally {
  stop()
  await closed
}
