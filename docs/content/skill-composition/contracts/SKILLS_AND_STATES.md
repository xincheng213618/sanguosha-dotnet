# Skills and applied states

Required when changing these mechanisms or their consumers. See the
[contract index](README.md) for related topics.

## Skill changes and availability

- Skill upgrades, persistent upgrade flags, and skill grants/replacements reuse `Runtime/Rules/ProgramSkillChangeRuntime.cs` and the frame-aware helpers in `EngineOwners/CoreGameEngineProgramSkillChangesRuntime.ProgramSkillChanges.cs` through the existing program nodes. Keep rule-specific trigger, cost, and phase qualification outside the shared mutation layer; do not add a turn/round prerequisite to skill changes themselves. Keep paid child state and returns on the original frame. New generals that reuse these operations inherit the shared `Skill changes:` checks instead of copying an upgrade implementation or fixture.

- Ordinary skill suppression, loss and borrowing use `skillState` / `ProgramSkillChangeRuntime`. `SkillAvailability` answers possession separately from effectiveness, and `MatchSkillBindingIndex` caches that answer. Invocation permission belongs to its actual window. Preserve distinct lifetimes, continuous predicates and invocation-scoped rules during migration. Record remaining exceptions in this topic. Keep a single shared validity answer and avoid extending legacy character-specific state stores.

- Skill validity must be derived from declared data in one owner. Do not replace character qualification callbacks with a predicate registry, interface list or new callbacks. Store restrictions separately from real skill grants, use one matching function, and keep window-scoped invocation authorization separate from possession and effectiveness.

- Raw skill-source admission uses `SkillAvailability` for selection, reveal, identity concealment and immutable mode content limits; preserve possession separately from effective admission. Applied equipment-skill restrictions use the same recipient restriction table and metadata matcher, including future equipment grants; real equipment-effect and draw-penalty rules keep their own facts.

- Source-dependent skill grants use declared `skillGrants` conditions, exact `ConditionalSource` relations and `ConditionalSkillGrantRuntime`; `SkillAvailability` interprets their eligibility for both reads and synchronization. Retain independent grants and the original dependent instance across condition exits. Source-loss invocation permission stays on the original frame, separately from ongoing source eligibility; recipient restriction conditions must not recurse through source-dependent skill queries.

- `noTreasure` queries actual field occupancy through `IsEquipmentSlotOccupied` in both skill availability and the program expression world. A represented card occupying the treasure slot counts. A virtual equipment effect does not occupy a physical slot. Missing equipment access yields an unknown result. This grant condition reads no derived skill state.

- Remaining source migrations include projected lord skills, private skill libraries and Guandu's printed-grant qualification. Guandu retains the printed grant and evaluates the recipient's current effective faction as a separate condition. Awakening and limited skills still include source-specific eligibility and once-only tracking. Reuse shared skill mutations for their effects and preserve their distinct consumption boundaries.

- In the before-damage window, an owner `chooseOption` with `"rememberFor": { "kind": "eventTarget" }` excludes the last accepted option for the original damage recipient. The record belongs to the owner, exact skill instance, trigger, result binding and recipient. The initial offer and answer validation read the same record. Declining the trigger leaves it intact. Turn and round advancement retain it. Replacing an encounter participant clears both sides of that seat's records, and an explicit skill reset clears the owner's records for that skill. Ordinary command replay reconstructs the private state.

- An activation completion hook can open a native follow-up after the original program’s instructions and movement children finish. A one-shot borrowed activation uses the issued actor and target to run the authorized prefix of that same program. The original and child frames keep the exact shared authorization. The child pays no ordinary activation quota and returns to its original frame after its native effects settle.
- A trigger completion hook can open a native follow-up after a triggered program’s instructions and children finish. Keep any settlement receipt on the originating trigger frame. When the hook opens a child, the child returns to that frame before the trigger finishes.

## Public pile grants

- A typed operation can declare `IInstancePileOperation` to enable multiple independently keyed piles in the registry. A program putting cards on another skill's public pile calls `EnsureForInstance` with the living owner's actual skill instance. The existing pile keeps its capacity. For example, 蜕生 deposits the hand in the pile owned by 赂存. The depositing program keeps its own frame, payment and movement return.
- A pile with a holder-based grant uses the same source instance across deposits. A transfer updates both affected holders only after the batch moves. Emptying a pile removes that grant alone. Death uses the normal public-pile cleanup and retires the corresponding grant.
- Count living holders once for hand-limit and normal draw bonuses. A granted skill's first-damage eligibility can depend on an earlier injury in the round, including one before the grant. Record the actual injury independently of activation and keep its first-occurrence flag on the damage frame.

## Phase choices and extra activations

- `choosePlaySuit` reads the current play phase use index. The owner confirms an available suit and its current count together on the paused program frame. Only the resulting choice is recorded. The discard binding stays private and its effective suit is frozen before the move.
- A typed trigger operation can implement `IProgramPhaseTriggerLimit` to read a public limit from its owner and the current live seat count. Chonglei uses the number of other living participants. The loader assigns the phase scope and rejects another limit or shared usage group. Eligibility, reservation, payment and the public skill rail use the same limit and skill-instance key. Leishi uses the count of cards actually shown by the most recent Kuangxin. A later show can qualify another card without increasing that count. Declining spends no use.
- `oncePerPhase` uses the phase usage store keyed by owner, skill, activation, result and suit. `addPhaseUse` increments a separate capped allowance for the activation's usage group. Legal actions and executor checks read the same adjusted limit. Ordinary activation spending remains intact, and phase expiry clears both the choices and the allowance.

## Named turn trigger uses

Turn trigger groups share the usage store key formed from owner, skill and declared group. An opening reveal can include the current committed use in its remaining count. Declining the trigger consumes no use. Resetting the group clears only its turn counter. A later skill suppression is a separate lifetime and applies to all entry forms of the affected skill.

A designation mark can be issued to one other living target of the current damage card. Validate the selected seat against the original action window at payment. Dun marks remain with the recipient when their issuer dies. A qualifying use spends one attributed count in source-seat order, including when the sampled target is unchanged. Equipment, responses and uses with several principal targets leave the count intact.

## Actual turn start

`ownActualTurnStarted` shares the frozen `ForeignActualTurnStartWindowFrame` with `otherActualTurnStarted` before Preparation. The acting seat is eligible only when alive and face up at entry. Equal priority places that seat first and preserves the order of other seats. A pending choice resumes against the original turn, candidate and context. For a selected marker recipient, `changeParticipantMarker` grants one mark to one other living seat. `turnStartBeforeNormalFlow` remains the existing Preparation window.

`predictTurnTargetCount` checks attack range at the other seat's actual turn opening. The private, round-scoped set of accepted numbers belongs to the owner's skill instance. Declining spends nothing. Track actual rounds even when no other round facts are needed. Never expose a secret number through public usage counters. On acceptance the current `ActualTurnProgression` owns the number and the issued ending candidate. At entry to Ending, freeze the count of distinct card uses by the actor targeting the owner. Reuse the actual use history, including targets subsequently withdrawn. `settleTurnTargetCount` claims that exact candidate once on the original ending frame. Both participants must still be alive. A later change of range or loss of the issuing skill cannot undo an accepted prediction. An unvisited ending expires with the turn.

## Draw rewards for issued markers

`drawForIssuedMarkers` is the sole effect of an automatic `drawPhaseEnded` trigger with `subject: owner` and `turnOwnerScope: otherLiving`. The `marker` identifies the attributed counts held by the phase actor. For Shengdu, marks from both the turn opening and Jieling belong to their actual issuer seat. Each living issuer with an effective trigger settles once in table order. Ordinary source-death cleanup removes that issuer's marks.

The original `DrawPhaseObligationFrame` supplies its actual `DrawCount` and freezes the count for each issuer and marker before running Draw-ended observers. A skipped phase or a phase with zero actual draws leaves the marks in place. This includes a full replacement of the phase draw. An inserted Draw phase qualifies independently. The issuer requests the product of the two counts through the native draw producer. Once issued, the draw and its movement children finish even after skill loss. Only then does the operation remove up to the frozen count for that issuer. Marks added during the reward and marks from other issuers stay separate.

## Issued Play-ending candidates

The early check for an empty Play-ending window queries the same issued-candidate pipeline as collection. An issued candidate can keep the window open after its last ordinary trigger binding disappears. The probe must be read-only. Consumption happens on the actual phase and the matching participant's original return.

An already authorized owned-card selection uses the same eligibility test at prompt issuance and when accepting the answer. The original frame may keep its explicit continuation after source loss. The skill owner, chooser and card holder must all still be alive, and the selected card must remain legal. On return from an awaited `selectAndMoveOwnedCard`, the original frame rechecks its explicit continuation permission. Triggered selections use the pending movement and original instruction. Activations use their selected-card payment receipt. Both keep the existing participant survival checks.

## Issued benefits at the actual end of a turn

After the due chain completes, the actual turn-end window collects candidates for every living seat. The candidate pipeline can supply an already issued benefit even when the recipient no longer has a bound turn-end trigger. Each benefit checks its original seat and turn before delivery. Ordinary bound triggers still require their own eligibility.

## Applied state lifetimes

- A permission for the recipient's next draw or discard uses the first completed native instruction issued after the grant. Match the draw owner or logical discard executor and the actual turn. `NativeLogicalDiscardInvocationRecordedEvent.LastBatchId` identifies the batch of the last completed primary material by movement sequence, just as the draw receipt identifies its final batch. Replay rebuilds this internal discard field. Multiple cards in one instruction yield one follow-up per grant. For 泽烈, bind all matching grants to that original batch before any follow-up draws or discards. Consume each grant before paying it, clear unused grants on actual turn return or recipient death, and preserve them through loss of the issuing skill.
- A two-card Cold damage replacement closes its logical discard when the second payment succeeds, before entering that movement window. If the first payment's children leave no second legal payment, `ColdDamageReplacementFrame.CompletedDiscardInvocationId` retains the shortened instruction's identity. When a multi-step program discard ends early after its last movement window has returned, retain the matching completion receipt on the issuing program frame until it resumes. Both paths return directly to the original owner without replaying any movement.

- Applied states outlive their caster and original skill. After application, evaluate the recipient's declared conditions, lifetime and removal rules; do not revoke a state merely because its caster died or lost the skill. Source qualification controls new applications and future windows; it does not requalify an already applied state. Read HP through the existing match health query, including its mode conversions and selected health receipts.

- Xianfu retires the original game-start relation when either participant dies. Returning to the same seat does not resume echoes or the Chouce target bonus. An echo already qualified by the lethal damage retains that occurrence's eligibility if its Xianfu owner lives and the original skill instance remains effective.

- Jiezhen's next turn-start instruction restores the owner's due conversions in their original order. Each restoration and acquisition settles its native children before the next conversion. The Eight Trigrams judgment route restores only that judgment's subject.

- Mou Hu Che Er's Kongwu uses its original paid origin to issue one equipment restriction through the target's next actual `TurnEnded` Before boundary. This lifetime skips the turn of issuance. The typed restriction suppresses both matching equipment skill grants and printed equipment effects, including cards with no skill grant. Field equipment and Wooden Ox read the same recipient restriction. The hand-size and HP qualification belongs to the original Play-phase settlement, and the draw penalty uses the original next-turn binding.

## Physical marks and hand limits

- A private draw mark belongs to a single stay in the recipient's hand. Apply `IHandDrawMarkOperations.MarkDraw` to the program's actual delivered IDs, independently of permanent physical marks. `CardZoneStore` clears the mark on a committed departure including hand-to-hand transfer, even if a skill is disabled or the entity later returns. `IHandDrawMarkQueries` supplies the source skill to rules and to the holder's own hand view. Sharing or revealing hand faces does not publish the private label. Explicit full diagnostic views include it.

- Permanent physical card marks use `CardEntityMarkRuntime`, `markInitialHand` / `markCards`, and the shared `cardMarkCount` read; keep mark identity independent of holder, zone, source skill and presentation label. Holder-dependent benefits remain separate rules. Printed Lord qualification belongs to the actual grant as typed setup/program source data and uses the single `PrintedLordSkillQualifications` matcher.

- The damage-derived hand limit uses actual applied damage from its original Play phase and contributes the latest assignment through the same turn. Recovery declared on that operation reads the paid native Draw result and retains its original actual phase token, including when a Play-ending insertion interrupts the phase. Each qualifying recovery returns through its own `ActualPhaseEndFrame` item and its issued invocation survives source loss while the owner remains alive.

### Hand-limit exemptions

- Multiple owners can issue independent suit exemptions for one user in the same actual turn. Apply the declared suits to the holder's current hand, including later acquisitions. A follow-up that requires a particular issuer reads the active grant for that beneficiary, binding and issuer. Another owner's grant cannot qualify it.

- `MatchHandLimitQueries` combines declared numeric modifiers with registered contributions. Xiugeng records the selected participants’ current hand counts together on confirmation. The shared skill store replaces the previous list for that owner and skill instance. At each recorded player's draw opening, the program compares once and freezes the requested draw count on its original frame. The recipient retains each issued hand-limit increase across later records and source loss. `AppendNumericRuleContributions` reads that amount from the recipient's record. Replacing an encounter participant clears the outgoing seat's bonuses and owned records and removes it from other records. Counted hand entities, discard eligibility, and payment use their own shared queries.

- `IHandLimitCounting` supplies the counted physical Hand set for manual discard, automatic discard and refresh after partial payment. `HandLimitCountingRuntime` combines active policies, mode benefits and issued relations through the single `IHandLimitExemptions` matcher. Counting exemptions leave numeric `handLimit`, discard permission and payment obligations unchanged. Physical exemptions require a registered card and actual Hand residency for counting.
- Continuing `cardPolicies` use `handLimitCardKindExemption` with optional `handLimitMatch`. Evaluate current source effectiveness, role, declared conditions and the applicable mark, kind, current physical rank, effective suit or color, and survival requirements. Qualification can resume against the same permanent mark without another grant. A mark alone grants no benefit to another holder. Unknown color stays distinct from known suitlessness and black. Legacy kind matching accepts the printed kind and also accepts Alcohol as Slash when the existing identity policy allows it.
- `IgnoreTurnObtainedHandCardsForDiscard` exempts cards that entered that player's Hand after actual `TurnStarted`. Same-zone no-ops do not count as entries. A real reentry qualifies. These entry facts serve that policy and do not establish general acquisition or payment.
- `IHandLimitExemptions.Grant` uses the original typed outcome, actual gift or physical movement. Freeze the original frame, instruction, slot, source, recipient, entity or selector and lifetime. Reissuing a key keeps the original record, including a terminal one. Later skill loss or death of the issuer does not itself revoke the relation. Real generated cards use their original initialization authorization, source, hash and per-entity slot, including creation without a program frame.
- Membership and counting share entity, selector and lifetime facts. Counting additionally checks current Hand and any declared survival condition. Membership alone confers no card-use permission, face access or exemption for another holder. Use, Played, provider, rescue and counterspell qualification retain their own rules.

| Lifetime or producer | Rule-specific boundary |
| --- | --- |
| 心幽、周年披挂 | Freeze actual `(turnNumber, turnOwner)` coordinates. The same entity can regain the benefit in the original recipient's Hand within that lifetime. Coordinate matching is independent of whether `TurnEnded` has occurred. |
| 陶谦招祸 | Issue at actual self-gift commit or completion of another player's gift from Hand. Require setup completed, positive actual turn, matching progression turn, and absence of `TurnEnded` and `ActualTurnReturned`. Physical-use prohibition reads the same relation with its own zone scope. |
| 移动谋黄月英集智 | Use `NativeDrawOutcome.ActualDrawIds`. Keep the original pre-first-turn exception and require the matching progression turn, actual owner on the cursor and no actual return where applicable. Counting also requires the recipient alive. |
| 佐军 | Freeze the real Hand entry at keep selection for the bound entity drawn by the ordinary draw. Leaving Hand ends that entry's eligibility. The recipient's later `TurnEnded` Before ends the lifetime. The issuing turn's end leaves it active. Mark and use, response and conversion restrictions read the same relation. |
| 邀作、魔天恩、魔诡伏、happy 幻术 | Permanently bind the real entity to the original recipient. It can regain the benefit on return to that Hand. 诡伏 also requires a living recipient for counting. Own-mark conversion and global mark reads keep their original scopes. 幻术 generation, face changes, destruction on transfer to another holder and rewards stay with their entity owner. |
| 武庙雄幕 | Permanently bind actual acquisitions to the original recipient's Hand. Match the current physical rank of 8, including after a face change. |
| 周年德化 | After the real zero-entity use completes all names, permanently grant the printed damage-card kind benefit for current and future cards. Skill removal leaves it in force. Earlier name prohibitions and numeric limit contributions keep their own rules. |
| Exact repeated judgment, 移动谋甄姬 and direct kind grants | Keep public grant metadata and write entitlement to the canonical relation store. 甄姬 deduplicates the same entity in the same turn through the shared judgment relation. Other permanent exemptions do not qualify for that protocol. |

Frozen turn coordinates, explicit actual-turn status, permanent identity, a
specific Hand entry and `SkillStateLifetime.Until` have distinct expiry rules.
`IHandLimitExemptionNativeLifetimes` marks terminal relations at the original
native turn cleanup, next source-owner turn initialization or applicable owner
death cleanup. Coordinate-only relations retain their own lifetime. Expiry uses
the global turn-effect grant sequence and contributes its sequence to
`TurnCardUseEffectsExpiredEvent` at the original cleanup point. Public effect
projection exposes only the existing judgment-entity and kind-grant recipes.
Judgment labels read actual matching Hand entities, and the kind DTO reads the
original issue and spec. Private grants do not expose their entity counts.

The loader validates `grantHandLimitExemption` bindings, selectors, explicit
turn conditions and `until`. The issued relation freezes the actual bound set.
An empty bound set issues nothing. Capture demand for `until` uses shared
descriptor metadata and the lifetime mapping.
The remaining composition gaps are rule-specific eligibility, actual payment,
card generation and some numeric hand-limit contributions.

## Equipment slot closure

- `SetEquipmentSlotCapacity` and `AbolishProgramOwnerAreas` mark `LastEquipmentSlotAbolished` only for the transition from at least one available subtype to none. An already closed slot, judgment-area loss and restoration do not emit this transition. A new complete closure after restoration qualifies again. The affected participant's effective skill owns any maximum-HP change and [issued attack-range relations](USE_LEGALITY.md#quotas-directed-rights-and-attack-range).

## Judgment attachments and generated equipment

- Judgment-area attachments use the shared attachment fact and physical movement lifetime. Slot occupancy is separate from delayed-card identity; direct judgment-area transfers preserve it, leaving ends it, and source loss does not revoke an issued attachment. Character code does not rebuild slot or payment proof ledgers.

- Generated equipment uses `EquipmentCardOrigin` and `EquipmentDestinationPolicy` through `GeneratedEquipmentRuntime`; random pile selection, private generation offers and native placement reuse the equipment composition nodes. Equipment's own entry/departure triggers declare `ownEquipmentOnly`; departing sources freeze before movement and reuse `ProgramInvocationAuthorization` on the owning movement window, never a replacement skill grant or character ledger.

- `IProgramEquipmentCreation.Create` registers one physical card outside the game with its active program issuer and matching equipment policy. Native placement then handles slot replacement and equipment skill grants. `AllowEquipmentTransfer` permits a direct Equipment-to-Equipment move under a destroy-on-exit policy. The same card retains its origin and passes its grant to the new holder. A move to any other zone retires it directly with the original movement reason. The OL Thunder Chariot permits such transfers and restricts its initial placement to the issuer. The Guandu Thunder Chariot still retires on any departure.

- Field equipment reads alternate representations registered by physical card ID. A representation occupies its declared slot in place of printed equipment effects for as long as it is current. Gujing supplies the original card kind and occupied slot from its actual placement. The field slot lookup applies the representation to the original printed kind, while the printed-effect list excludes the represented physical card. Historical departure and private card views retain their original boundaries.

- Use `offerGeneratedEquipment`, `selectRandomPileEquipment` and `placeBoundEquipment` for the Pu Yuan composition. Keep destruction on actual discard entry distinct from shop equipment destruction on leaving Equipment. `equipment.destroyedThisTurn` counts actual destruction batches through the movement journal. Random placement into an empty slot and actual equipment use keep their native qualification. Generic JSON placement for Judgment attachments remains a separate gap.
