import { useEffect, useMemo, useRef, useState } from 'react'
import type { OperationPreferences } from '../preferences.ts'
import { projectDecision, type Draft } from './decision.ts'
import type { RoomInput, RoomView } from './protocol.ts'
import { useArrangement } from './useArrangement.ts'
import { canQuickConfirm } from './tableTools.ts'
import { fanVariants } from './selection.ts'

export type Decision = ReturnType<typeof useDecision>

export function useDecision(view: RoomView, submit: (input: RoomInput) => void, disabled = false, prefs?: OperationPreferences) {
  const [draft, setDraft] = useState<Draft>()
  const [aim, preview] = useState<Draft>()
  const [fanDraft, askFan] = useState<Draft>()
  const autoTarget = prefs?.autoTarget !== false
  const smartResponse = prefs?.smartResponse === true
  const model = useMemo(() => projectDecision(view, aim ?? draft, disabled, {autoTarget,smartResponse}),
    [view, aim, draft, disabled, autoTarget, smartResponse])
  const fan = draft?.key === model.blank.key && !aim && fanVariants(view, model.state.options)
  const choosingFan = fan && draft === fanDraft ? fan : undefined
  const aiming = !!aim && !disabled && model.state.selectedCards.length > 0
  const clearing = useRef<{frame: string; revision: number; count: number} | null>(null)
  const stage = model.state.staged
  const arrangement = useArrangement(view,model.state,submitAction)

  // Clear a staged payment by undoing its own toggles one at a time. Recheck
  // frame and count on each reply. A reset may never decline, pay, or answer
  // a new frame using the previous frame's choice handles.
  function undoOne() {
    if (!stage?.undo || disabled || !view.game) return
    const input = projectDecision(view, model.selectAction(stage.undo.id)).input()
    if (!input) return
    clearing.current = {frame: stage.frameKey, revision: view.game.revision, count: stage.count}
    submit(input)
  }
  useEffect(() => {
    const previous = clearing.current
    if (!previous || disabled) return
    clearing.current = null
    if (previous.frame === stage?.frameKey && previous.revision !== view.game?.revision &&
        previous.count === stage.count + 1) undoOne()
  })

  function confirm() {
    if (arrangement.active) return arrangement.confirm()
    if (fan && !disabled) return askFan(draft)
    const input = model.input()
    if (input) submit(input)
  }

  function submitAction(id: string) {
    const shop = model.shopInput(id)
    if (shop) return submit(shop)
    const action = model.state.actions.find(a => a.id === id)
    if (disabled || !action) return
    // A chain has already confirmed its own exact step. Its only target may
    // also be preselected on the board. Do not re-enter the editor in that case.
    if (!arrangement.active && action.id === model.state.selectedAction?.id) return confirm()
    const next = model.selectAction(id)
    // Additional costs (even optional ones) must always be offered to the user.
    if (action.maxCards || action.maxTargets) return setDraft(next)
    const input = projectDecision(view, next).input()
    if (input) submit(input)
  }

  return {
    ...model.state,
    showSkillHints:prefs?.showSkillHints,
    choosingFan,
    ...(fan && {
      options:[],
      hint:'已选【杀】，请确认目标',
      confirmLabel:'确定',
      canConfirm:!disabled && !choosingFan,
    }),
    ...(arrangement.active && {
      canConfirm:arrangement.ready,
      selectedCards:arrangement.selected,
      availableCards:arrangement.cards,
      availableTargets:arrangement.seats,
      selectedTargets:arrangement.selectedSeats,
    }),
    arrangement,
    aiming,
    beginAim(id: number) {
      if (disabled || stage || arrangement.active || !model.state.availableCards.includes(id)) return false
      const next = model.state.selectedCards.includes(id) ? draft : model.selectCard(id)
      if (!next || !projectDecision(view, next).state.availableTargets.length) return false
      preview(next)
      return true
    },
    finishAim(seat?: number) {
      // The drag is a temporary projection over the user's existing draft.
      // Dropping off-target restores it, and even a valid drop never submits.
      if (aiming && seat != null && model.state.availableTargets.includes(seat))
        setDraft(model.state.selectedTargets.includes(seat) ? aim : model.selectTarget(seat))
      preview(undefined)
    },
    selectCard: (id: number) => {
      if (arrangement.active) return arrangement.chooseCard(id)
      const toggle = stage?.toggles.get(id)
      if (toggle) submitAction(toggle.id)
      else setDraft(model.selectCard(id))
    },
    selectTarget: (seat: number) => arrangement.active ? arrangement.chooseSeat(seat) : setDraft(model.selectTarget(seat)),
    selectAction: (id: string) => setDraft(model.selectAction(id)),
    toggleSpear: () => setDraft(model.toggleSpear()),
    selectSkill: (id: string) => {
      const next = model.selectSkill(id)
      const only = model.state.actions.find(a => a.id === next.actionId)
      if (!disabled && only?.kind === 'UseProgramSkill' && only.skillId === id &&
          !only.maxCards && !only.maxTargets && !only.fixedCardIds.length && !only.fixedTargetSeats.length)
        return submitAction(only.id)
      setDraft(next)
    },
    addAllHand: model.allHand ? () => { if (!disabled && model.allHand) setDraft(model.allHand) } : undefined,
    recommendDiscard: model.suggestedDiscard ? () => {
      if (!disabled && model.suggestedDiscard) setDraft(model.suggestedDiscard)
    } : undefined,
    clear: () => { preview(undefined); setDraft(model.blank); arrangement.clear(); undoOne() },
    chooseHandSlot: (id: string, slot: number) => {
      if (disabled || !model.state.options.some(a => a.id === id)) return
      const input = projectDecision(view, model.selectAction(id)).input(slot)
      if (input) submit(input)
    },
    quickConfirm(seat?: number) {
      if (prefs?.doubleClickConfirm === false || aiming || disabled || arrangement.active) return
      // The first click can toggle off a preselected recipient. Rebuild that
      // same legal choice on the second click, with the normal safety checks.
      if (seat !== undefined && !model.state.selectedTargets.includes(seat)) {
        const next = model.selectTarget(seat)
        const ready = projectDecision(view,next)
        const input = canQuickConfirm(ready.state) && ready.input()
        if (input) submit(input)
        else setDraft(next)
      } else if (canQuickConfirm(model.state)) confirm()
    },
    confirm,
    submitAction,
    endPlay: () => {
      if (model.state.endAction) submitAction(model.state.endAction.id)
    },
  }
}
