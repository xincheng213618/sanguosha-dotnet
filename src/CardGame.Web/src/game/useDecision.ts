import { useMemo, useState } from 'react'
import { projectDecision, type Draft } from './decision.ts'
import type { RoomInput, RoomView } from './protocol.ts'

export type Decision = ReturnType<typeof useDecision>

export function useDecision(view: RoomView, submit: (input: RoomInput) => void, disabled = false) {
  const [draft, setDraft] = useState<Draft>()
  const [aim, preview] = useState<Draft>()
  const model = useMemo(() => projectDecision(view, aim ?? draft, disabled), [view, aim, draft, disabled])
  const aiming = !!aim && !disabled && model.state.selectedCards.length > 0

  function confirm() {
    const input = model.input()
    if (input) submit(input)
  }

  function submitAction(id: string) {
    const action = model.state.actions.find(a => a.id === id)
    if (disabled || !action) return
    if (action.id === model.state.selectedAction?.id) return confirm()
    const next = model.selectAction(id)
    // Additional costs (even optional ones) must always be offered to the user.
    if (action.maxCards || action.maxTargets) return setDraft(next)
    const input = projectDecision(view, next).input()
    if (input) submit(input)
  }

  return {
    ...model.state,
    aiming,
    beginAim(id: number) {
      if (disabled || !model.state.availableCards.includes(id)) return false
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
    selectCard: (id: number) => setDraft(model.selectCard(id)),
    selectTarget: (seat: number) => setDraft(model.selectTarget(seat)),
    selectAction: (id: string) => setDraft(model.selectAction(id)),
    clear: () => { preview(undefined); setDraft(undefined) },
    confirm,
    submitAction,
    endPlay: () => {
      if (model.state.endAction) submitAction(model.state.endAction.id)
    },
  }
}
