# Card-use history and resolution

Required when changing these mechanisms or their consumers. See the
[contract index](README.md) for related topics.

## Actual-use and phase history

- A committed-use contract can request `RequiresPlayPhaseOrdinals`. Operations opt in with `IActualPlayPhaseUseLedgerOperation`. Each action ID records its one-based ordinal among the phase owner's actual uses and the effective suit at that same boundary. Nested uses and repeated targets leave the original entry intact. Each new Play phase, including an inserted phase, starts a fresh sequence.
- Consumers of `IActualPlaySuitCounts.CountUses` also request `ActualCardUseSuit` so native and converted cards capture their effective suit before payment. A qualifying response use counts once. A card merely played in response contributes no use. Suitless actions retain their ordinal and contribute to no suit count. The query returns zero for other seats and outside the current Play phase.

- `MatchesPreviousActualUse` compares declaration-time appearances of two adjacent real uses by the same original declarer, across phases and turns. It shares predecessor selection with `FindPreviousActualUseTargets`. The history captures effective suit and positive rank on demand. Genuine self-supplied Slash defenses and native counterspells occupy their accepted use position. A played-out response does not. Missing ranks and absent suits cannot match, but the use still occupies its position. Freeze the result on the actor's committed candidate before any child resolution.

- Actual card-use history is derived from shared acceptance, native declaration, target-confirmation, finalization, role-update and completion facts through `IActualCardUseHistoryQueries`. Compose rule predicates and target sets with shared fact expressions; do not add per-character history predicates, collectors or proof ledgers. Preserve accepted versus confirmed/finalized/completed order, accepted declarer versus current actor, provider/responder identity, and the turn scope at each real sample. Keep latest targets, established-ever relations and window cutoffs distinct; real native uses without an Action must not acquire a fake ActionId. Freeze the history point and accepted qualification on the original frame for continuations instead of refreshing them from later nested history. Sequence rules compose accepted and immutable first-finalization views at the real window cutoff, without another pair ledger or a refreshed completion point.

- Actual-use occurrence reads preserve the original native declarer and declaration order, including their real response identity. Choose a completed-turn boundary explicitly when required; candidate-window and current-time cutoffs remain separate. Do not count accepted-only attempts as declared uses or silently widen self-supplied responses to other response origins.
- Xiasheng compares the actor's remaining hand at each window. Draw at committed use returns to that same use. At target finalization, evaluate extra targets with the current hand and carry the issued choices on the original frame. Only the OL skill instance reads the public Qiumu color change. Chunhui reserves each outstanding pair on the first qualifying finalized target or subsequent target addition. Qiumu checks the current turn's first-finalized primary targets and later designations on the same action at dying entry, independent of the damage source.
- `FindPreviousActualUseTargets` follows the original declaration across actual turn boundaries. It selects the immediately preceding real use by that declarer and reads its latest accepted or confirmed primary targets at the requested cutoff. An intervening use without targets still occupies its place in the sequence. An optional actor draw using `previousActualUseCommonTargetCount` freezes the intersection of those targets and the current first-finalized primary targets on the original card-window candidate. A positive count opens the offer, and its accepted frame issues the ordinary native Draw before returning to the card.

- Shenyu uses the same native weapon query both when offering the original Ending choice and when executing it. The query reads the skill owner's damage and qualifying use declarations in that actual turn, including Unexpected Assault even when its reveal causes no damage. The blade must still be equipped by another living participant at each check.

- Card-use confirmation expressions read each real confirmation separately: the confirmation view retains the raw event targets, while latest/observations retain designated targets. Confirmed targets, normalized primary targets and sampled phase survive ordinary role/target updates as last-confirmation metadata; confirmation does not imply finalized/Established. Match declared kinds through the shared card-kind matcher, preserve unknown reads and real identity comparisons, and choose live qualification versus a frozen boundary cutoff explicitly.

- Actual phase history uses the original phase-start facts and shared actual-skip facts through `IActualPhaseHistoryQueries` and `phaseCount`. Restoring a phase is not a new entry; skip requests, substitutions and skill payments are not actual skips. Preserve natural, inserted and extra-draw occurrences, actor/turn scope and journal cutoffs; keep distinct cost facts where a rule counts payment rather than outcomes.

- Repeating an actual skipped phase during Ending detaches the original Ending cursor and its accepted program using the shared phase schedule. The selected Judgment, Draw, Play or Discard uses the original native phase producer under the same turn and player. Return through the original Ending token and candidate after the repeated phase, keeping the original turn's delayed flags scoped to that return. A completed replay never opens another Ending or issues another turn.

## Native execution and typed returns

- `IActualTurnNextJudgment.Grant` records the issuing skill instance and the revealed physical hand card on the current actual turn. The next judgment of any participant consumes that reservation before checking the draw pile. An existing curse takes priority. Otherwise the card must be in the issuer's hand at that instant, even if it left and returned. Losing the issuing skill does not cancel the reservation. A missing card falls back to the normal draw pile, and a new actual turn clears any unused reservation.
- A reserved hand card enters the judged participant's Judgment zone face up with `JudgmentReveal`. Only this initial departure belongs to the Judgment frame's native movement settlement. Resolve hand-loss children before collecting replacement candidates, then return through the original judgment and deliver its final card. Normal deck reveals, curses, replacement costs and later dispositions keep their usual movement ownership.

- `ICommittedUseVirtualSlashes.Follow` issues a normal virtual Slash from a completed single-target action. Its waiting program retains the original action, direction, target, child use and child action. Nested uses suspend each older cursor until its own attack returns. Refund the prior action at most once, even if another effect already refunded it. During the user’s Play phase, the new declaration independently checks and records its own quota. A blocked follow-up creates no debit. Refunding quota leaves actual-use history intact.
- `increaseDamageToEmptyHand` reads the pending recipient's live hand when the operation executes. Place it after the awaited discard so that all resulting movement triggers finish before the damage adjustment.

- `guessMatchingHandCount` asks once on the original committed action. The offered integers and AI prediction may use only the public hand size and used card category. On acceptance compare the effective category with printed cards still in the user's hand. Store the absolute difference and capped streak as number bindings on the issuing program. The game-scoped count belongs to its observer, skill instance, trigger and binding. Any error resets it. Declining the trigger leaves both the count and turn allowance intact.
- In a contracted `cardUseCommitted` trigger, `useVirtualSlash` with `target: owner` can name `eventSource` as either `targetRef` (the owner attacks the original user) or `actorRef` (the original user attacks the owner). These directions are mutually exclusive and do not accept a result binding. The source is the user of the committed action, including a qualifying response use.
- This forced Slash has no physical cards, ignores distance and consumes no Slash quota. The native legality query still checks use and target prohibitions. The issuing program retains the original action and the child use identities while the parent attack, Duel and nullification cursors are suspended. The child's own use and response windows finish before attack cleanup releases the original cursors and advances the waiting instruction.

- A per-target `cardUseCompleted` trigger with `ownerRelation: conversionSource` and a named `sourceViewAsId` can test `cardUseDamagedEventTarget`. At actual damage application the native use records each affected seat once in `CompletedDamageParticipants`. Completion freezes the result separately for each living principal target. Damage redirected to another seat only counts for the seat that took it. Response uses, targetless triggers, single-action instances and late evaluation are excluded.
- On these completion triggers, `loseHp` accepts `target: owner` with `targetRef: { kind: eventTarget }`. The frozen event target also identifies the victim when an HP-change window or dying child resumes. The original use continues with its remaining candidates.

- `assignedRecipientDraws` freezes an ordered list of distinct living seats and positive amounts on the original Ending candidate. The native Draw cursor uses the corresponding count on each attempt. Complete that recipient's replacement, movement and observers before advancing, without recalculating another seat's amount. An empty allocation generates no candidate.

- Follow a real card-use resolution chain to identify reusable facts, conditions, trigger windows and effects. Keep actual use/response facts separate from quota accounting, and keep nested resolution on owning frames; a Slash example is a path through common rules, not a separate family of skill implementations.

- Native zero-entity attacks with the standard completion protocol declare that role on their original `CardUseFrame` at issuance; `CoreNativeSlashCompletionRuntime` owns their completion window and existing typed return. Do not add per-character completion hooks for that same protocol. Keep group-card iteration, material retirement and rule-specific post-use progression in their actual owners.
- `INativeProgramDuelUses` issues one zero-entity Duel with the producer's exact designated seats. Native trick resolution advances through the targets and returns one `NativeProgramDuelResult` to the producer after any attack cleanup. A nested producer suspends the completed incoming card's cursors until the return. A standalone activation supplies its exact skill source and selected targets and receives the same return without a suspension. A committed movement batch belongs to the live Duel through its frame ancestry. Last-hand loss uses the batch's positive-to-zero hand count and remains recorded on that Duel through completion. A producer that reacts during resolution can read the matching batch through `FindLastHandLoss`.
- Jiuxian selects the Duel target after the original bound recast and its children complete. Its optional recovery belongs to the native window for actual damage from that exact Duel, from the original user to its designated target. The window carries the issued invocation, and the recipient is chosen from the damaged character's current attack range.
- `INativeHandDrawTwoUses` freezes an offered material's exact hand entry for its actual user. The producer rechecks this entry when issuing the converted use, which spends the same material and enters the native DrawTwo resolution. The issued use returns to its producer after completion and restores any suspended original attack cursor, including an active program damage attempt.
- Luelve's counter-Slash allocates a native card action ID independently of its use frame ID. The accepted action and original use frame keep their respective identities through targeting and completion.

- A `RequiresVirtualSlashAction` callback can request an original use action for the virtual Slash actor before its frame is issued. Mobile Sidi registers the live prediction check here and observes the first actual non-delayed use at the shared committed-use window. Full native windows independently determine alcohol and armor handling.
- A program that selected multiple targets for one zero-entity Slash can issue their ordered list through `BeginProgramVirtualSlash`. The native legality query screens those targets without charging a Slash use. Each target uses the original card-use identity, and the final attack cleanup returns to the program once.
- A legacy virtual Slash with no action freezes its initial damage on the use frame before any target window. Initial and appended targets enter `BeginLegacySlashTargetResolution` on that same use. Only the initial declaration opens the first-use window. Each subsequent target starts with the frozen amount. The producer resumes once all targets finish.
- When `offerSameTypeDifferentNameOrExtraTarget` declares `forbidAddedTargetResponse`, appending a target issues a response rule on that use for that seat alone. A gift issues no rule. The newly appended seat skips a second aid offer from the same target traversal. Earlier editions retain their original response rights.
- Legacy completion observers can admit a second seat when the original producer selected exactly the first seat and its aid target issued the matching prohibition for the second seat on this use. They retain the actual final targets. With no completion observer the legacy use returns directly to its producer, without a synthetic action or a finished-action event.

- A typed rule on an actual `CardUseCompleted` or `CardUseTargetsFinalized` window registers its qualification and opening in the same runtime module with the same order. The qualification reads the boundary's accepted action without mutation. The window freezes eligible orders and rechecks each before opening its child. It advances its cursor before the child opens, then the child returns to the original window to settle the remaining candidates.

- Native completions with distinct semantics still include Boundary Liu Feng's next-target progression, God Xun Yu's Qizheng, and producers that return an exact ending entity or a fixed kind. Preserve these outcomes when migrating common completion. Delayed placement, producer-specific qualification and paid child returns have their own owners.
- OL Yisuan recognizes native Trick cleanup from Processing to the discard pile, including Iron Chain's dedicated finish reason. The original use and the current discard entry of each material authorize the offer and the later claim.
- Lianju attributes the physical material of a native response use to its actual user, including autonomous responses that pay with an authorized foreign hand card. The original recipient's next Ending reads its own turn's use records and the cards' current discard entries and printed colors.
- Sijian keeps the issued discard obligation for the selected seat and the action sequence at issuance. The first subsequent actual use by that seat claims it at the original native completion, including a qualifying response use. Suppression of the living issuer leaves this already-issued obligation in place. The debtor pays on the original completion's program frame.
- Xiaojie issues the response prohibition on the incoming Slash frame for the affected seat. The original Slash completion owns the later reward. A reproduced trick uses current legal targets and returns from its own native resolution before the Slash continuation resumes.

- Native card-use returns preserve the parent program's chosen inputs. Declare named use results on the original instruction and read their completed execution targets explicitly; do not rewrite parent selections or reconstruct primary returns through character adapters. Keep declaration, designated and executed targets distinct, and preserve real typed producer returns.

- Slot-matched uses read the accepted equipment subtype from the original program frame after earlier movement and draw children return. The current draw pile supplies both the presence check and the legal candidates. Only an absent subtype produces `missing`. A blocked recipient leaves a matching card in place and produces `unavailable`. The native child return verifies the recipient, subtype, physical card and `used` result on that same frame.

- A random deck equipment use hands its committed placement and replacement batches to the original program's movement continuation when the native use finishes. The return keeps the old equipment's actual destination and links any Wooden Ox grain batch to that replacement. The program checks the same batches when its movement observers run.

- Native trick continuations use `INativeTrickContinuations` over the original window's parent use, ActionId, stage and typed return. Do not rebuild character Matches/proof chains or add another identity ticket. Committed windows keep their earlier lifecycle position; legitimate actor/target changes read the original use's current state, while material residency, delayed placement and producer-specific returns retain their actual owners.

- Native execution targets are ordered occurrences on their owning frame and may repeat a seat. Mutate the actual cursor slot at one shared boundary; keep declaration/designated targets distinct from live execution targets. Shared continuations consume their original typed return and cursor facts, not character target-tail whitelists or private redirect ledgers. Completion trusts accepted native mutations instead of replaying character proof histories; public notifications are not internal execution proofs.

- Bingzhong's committed additional targets get their target-designation candidates from the same original use. The native target window returns to that use after settling the newly eligible observers.
- Compulsory finalized-use additions read the accepted action and its original material locations before the finalized target window collects candidates. The original use keeps its existing targets followed by the additions. The action update and typed continuation carry the expanded target list into Slash or ordinary trick resolution.
- Before offering Yiju, read the original live use and check that its only designated seat is still the skill owner. The accepted owned-card selection follows its original payment and movement path.

- Shutu's Slash keeps the original proposed targets and physical costs with its source receipt. Before native acceptance, the action still carries the proposed targets while a paid redirect can change the live slots. Once accepted, the same native action and owning use carry the execution targets used for the typed return.

## Sole target assignment

After compulsory additions, `FinalizedSoleTarget` handles uses with a single principal target before finalized-use history and ordinary target triggers. The first accepting rule pays once and takes one match RNG sample from the legal seat list. `SoleTargetAssignment` on the original `CardUseFrame` records the outcome, including a draw of the same seat. The event is for observation only.

When the target changes, update the action, native target list and pending Slash attack state together. Recompute armor bypass for the new seat. Discard earlier target-card and hidden hand-slot selections. Snatch and Dismantlement issue a fresh selection at effect resolution. Preserve the original continuation, payment and secondary roles.

If a rule imposes HP loss for retaining the original target, the finalized window advances its native trigger cursor before issuing that loss. The same window waits for HP change and dying returns. An end-Play request belongs to the actual user's own Play and takes effect after the original card and its children settle.

## Effect episodes and damage adjustments

### Native effect episodes

- `INativeCardEffectEpisodes` schedules repeated effects on the original `CardUseFrame.EffectEpisodes`. The use holds one native `Trick` or `Simple` continuation, attack seeds indexed by actual execution slot, the Fangtian target progression and the group-damage source. Each producer issues its own episode with source, instruction and issuance slots, priority, copy count, scope and continuation kind. The shared scheduler orders by priority and actual issuance, using the accepted frame data without character dispatch or event proofs.
- Declare whole-use, frozen-target, live target-occurrence and paired-target scopes explicitly. A target-local copy ends its cursor and clears the group continuation at that slot. Whole-use Slash restores each slot from its own captured seed, including repeated seats, and requires a real seed for any later target. Accumulated damage, material and typed returns stay with the original use.
- `HasPending` reports unstarted, uncancelled copies while the match is ongoing and the use remains effective. `IsActive` reports whether a copy still owns native continuation, including the last copy's material-retirement timing and movement reason. An empty target set or a delayed entity that cannot be placed again can consume a copy and advance the queue. `IsCompleted` supports completed returns and `IsSettled` includes cancellation. Actual damage, recovery and movement results retain their own facts.
- An issued episode survives the producer's later death or skill loss. Read `ContinueAfterActorDeath` for the active copy. When there is no active copy, use `ContinueOriginalAfterActorDeath` for the original effect only if an actual producer issued that permission. It defaults to off.
- After the current native child returns, [whole-use invalidation](RESPONSES_AND_VISIBILITY.md#card-action-invalidation) releases the active cursor and settles the remaining queue. Unstarted copies are cancelled without starts or ordinal increments. Target immunity and an individual counterspell affect their own scope.

| Producer | Rule-specific boundary |
| --- | --- |
| Same-kind payment, automatic trick repeats, Guandu and mode repeats | Issue whole-use effects. Payment and mode eligibility stay with the producer. Guandu requires current native target legality before starting its copy. |
| 费祎合众 | Bind the original turn grant and rank match to the actual use before issuing a whole-use episode. A returned grant frame can supply its original source identity. |
| 乐大乔姊希 | Issue the exact live execution slot after selection and judgment. Borrowed Sword retains its execution pair. Repeated seats are resolved by slot. |
| 魔孙权权御、谋黄月英秉才 | Issue paid whole-use effects. 秉才's zero-entity self-rescue Alcohol repeats recovery using the original typed producer and Dying return without recording another use or rescue. |
| Incoming single-target repeat with range-based draw | After all episodes settle, the reward owner evaluates its own survival, source effectiveness and current attack range. Episode permission does not grant reward eligibility. |
| 谋黄权巧对、谋蒋济应时、school repeats | 巧对 keeps its gift payment and whole-use invalidation separate, and consumes a repeat of a delayed entity without placing it again. 应时 keeps its frozen targets and Borrowed Sword pair. School repeats require the actual damage-trick qualification. |

`issueCurrentCardEffectEpisode` declares scope, copies and continuation policy in
the original `CardUseCommitted` or `CardUseTargetsFinalized` window, with an
explicit execution slot where required. Native producers use the same issuance
boundary. Later first-issuance windows are outside the current contract.
Remaining composition gaps include native qualification, choice and judgment,
payment, matching future grants, post-completion rewards and special native
issuance. Those rules and their receipts stay with their producers.

### Damage adjustments

- `grantNextDamageTakenBonus` issues a positive, stackable bonus to the movement source on the actual turn. Each target's attack attempt reserves only its matching grants. A nested hit cannot reuse those grants. Consume the reservation on positive applied damage to that recipient, preserving grants added in the meantime. Prevention leaves grants available, and the next actual turn clears all outstanding grants. Source loss does not revoke issued bonuses.

- Native damage freezes `TargetWasFaceDownAtApplication` on the same `DamageFrame` as the applied HP. A post-damage trigger can check both this value and the current orientation after dying and recovery have returned. A flip paid for a rescue cannot retroactively change the original damage condition.

- The native damage application records the target's HP on the original `DamageFrame` immediately after its armor and HP changes. A dying observer such as Shajue reads this value through the original dying parent. Its card causes and non-damage dying eligibility retain their own rules.

- Shanhe Sanshou armor admits its damage-prevention candidate through the effective field equipment and its original equipment skill instance. Armor suppression and bypass qualify against the actual damage attempt. The issued skill finishes its reveal and cleanup on the original frame.

- Huxin Mirror uses effective field equipment and its exact skill instance for the offer and the unpaid admission. Once the mirror actually leaves equipment as payment, the original damage owner reads that movement receipt to finish prevention through any movement children.

- Kunlun Mirror uses effective field equipment and its exact treasure skill instance for both learning and prevention. The holder learns the effective trick name after actual applied damage. Later prevention reads that holder's remembered name and current equipment on the actual damage attempt.

- Fixed effects already issued for a card use use `CardUseFrame.CardDamageAdjustments` and `CoreGameEngineCardUseLifecycleRuntime`; current-occurrence damage changes stay on the actual damage attempt. Preserve whole-use versus target scope and card-damage versus additional-damage layers. Do not rebuild character boost ledgers or requalify paid effects when their source disappears.

- The `adjustCurrentDamage` step changes the exact live recipient in the before-damage window. When a binding declares both directions, each must follow a distinct option of the same choice. A reduction to zero prevents that recipient's damage while the original binding finishes its remaining steps. An elemental chain can use the signed adjustment for each recipient, with the propagation base restored between recipients.
- An outgoing damage trigger can pay the pending amount with `loseHp` and immediately add that amount with an unconditional `adjustCurrentDamage`. Both steps read the same `windowAmount`. The actual HP loss authorizes only that adjustment on the original program frame, even after owner death or skill loss. Subsequent skill replacement still requires a living, eligible owner. The source's damage-to-HP-loss policy has already been checked when that window returns. A new chained recipient or repeated effect checks the policy afresh.

- The damage owner records whether a reduction or prevention executed for its current recipient. These facts survive later increases, and the next chained recipient starts with its own facts. The `damageMitigatedEnding` window runs once after that segment settles and before propagation or return. The same window covers explicit prevention before HP payment. A response or invalidation that skips the damage attempt leaves no mitigation to observe. The window can run for any eligible living skill holder and returns to the original attack.

- A follow-up Draw referencing the event source can require `eventSourceExists`. That guard leaves the adjustment in effect when the attack has no source. For signed adjustments, AI compares the original and adjusted amounts using the native public damage prediction, values fixed-count Draw compensation for its actual recipient, and excludes the remembered branch when estimating an optional activation. Option selection ranks the already published choices with the same damage and fixed-count compensation valuation.

- Yizheng returns each paid maximum-HP cost to the original damage attempt. It rechecks that attempt's actual target before charging another donor. If the target dies during a paid cost's children, previously paid support remains accounted for and the native attempt resolves the unavailable target.

- Jielie retains its chosen suit and Kangge recipient on the original prevented damage. Once the HP loss is paid, suppression during that payment's children leaves the original gift due while the owner and recipient remain eligible.

- Ni Zun attributes the turn's qualifying card use, round retrieval count and consumed damage penalty to the holder who produced each fact. Another holder has an independent damage calculation and turn-ending eligibility.

- Zhuihuan retains the original source order on its retaliation frame. The current source's discard or damage children settle before the next source's HP comparison.

- Fuan qualifies its follow-up with positive damage to the selected target attributed to the issued Slash's native use ID. Standalone damage from a child window retains its own resolution identity. The strike retains whether its consumed suit came from a relaunch. A suit recorded through relaunch keeps that origin for its later strike, which still offers the seal after a hit.

- Barbarian Assault keeps its original card user and assigned damage source on the group continuation. A living assigned source remains responsible after skill loss. If that replacement source dies, a later failed response starts a source-less damage attempt while the original use continues with its assigned seats.

- Chained damage takes its source eligibility from the original damage source when the continuation advances to its next recipient. After that source dies, propagation retains the original use and proceeds without a damage source or credited killer. The source-less flag travels with the continuing damage attempt, including across nested dying and death windows.

- The actual-turn owner Slash recipient fact is captured by native applied damage when requested by the match. It uses the damage's effective Slash channel and actual source. It includes damage earlier in the same actual turn and starts empty on each new normal or extra turn.

## Recovery applications

- `anyRecoveryThisTurn` reads a fact on the actual turn. A positive native `RecoveryAppliedEvent` with a matching original recovery frame and increased HP sets the fact. Attempts at full HP and HP loss leave it unchanged. It survives phase changes and resets at each actual turn start.

- An issued actual-turn target recovery binding freezes the owner, target, turn and declared trigger. A positive native recovery of that target captures the original binding on its HP-change context and returns it through the native recovery window once per recovery. A living owner keeps that issued benefit through source loss. The binding expires at the issuing turn's ending boundary.

- A native rule's direct HP loss records the actual loss on its owning rule frame. If the participant enters dying, the original frame and recipient identify the rescue continuation. HP-change observers return to that same frame after rescue or death. The loss has no damage source and does not produce damage facts.

- `INativeRuleRecovery.Drain` processes the equipment recovery and HP observations queued on the original native payment frame before that payment continues. A replaced Silver Lion recovery returns to the same frame with its equipment movement reason and original recipient.

- `CoreNativeRecoveryFramesRuntime.ApplyRecovery` applies capped HP recovery from the current original `RecoveryFrame`. Ordinary Peach and the program `Recover` step use the returned before and after HP. Request amounts, replacement admission, dual-health selection, and the typed continuation stay with their native or program producers.

- Program recovery requests freeze `ProgramRecoveryOrigin` on the original queued `RecoveryAttempt`; actual HP applications use the original program's `RecoveryApplications`. `HealthContinuationRuntime` owns their shared receipt reads and typed replacement returns. Preserve issued source, amount, target, dual-health and native return boundaries; use the accepted candidate and original reward movement receipt instead of copying match history to prove output events. Requested, Applied and Chosen events retain their real history consumers; native rescue and dying-entry protocols keep their own facts.
- A program operation that needs its recovery outcome keeps `OperationRecovery` on its original frame. Direct recovery records the actual HP gain. A queued replacement returns the gain of the original recipient and the redirected recipient's seat and actual gain after its children settle. A request with no native child returns zero. Qiaoshi reads that result after draining the original health children and gives the original living damage source its draw.

- Kangrui retains the paid draw on the original damage observer. After its children settle, a living chooser may choose a consequence for the original living recipient. An accepted choice drains its health children before issuing any further grant to that recipient.

- Xizhen keeps its marked recovery target on that same operation receipt. It drains ordinary or replacement recovery and the resulting health windows, then reads the original target's current wounded status to decide the draw.

- Native card recovery reads the current `CardUseFrame.RecoveryApplication` through `NativeHealthRecoveryRuntime`. Capture from the real top `RecoveryFrame` before notifications; the same application is idempotent and conflicting writes fail, while a later real recovery on the same use may replace it for another target or effect. Share the HP/material return matcher and keep original Dying, responder, Peach/self-Alcohol and native physical-group boundaries separate. Issued recovery-use links consume their original typed producer relation; do not copy event history to re-prove Applied or Issued output notifications. Zero-delta applications may retain a receipt and notification without authorizing a positive HP child.

- The ordinary rescue Peach and the issued zero-entity Peach from the four-suit discard use the same native rescue calculation. The bonus uses the effective faction of the actual Peach user and the original dying target. The zero-entity use freezes rescue-only policies on its simple-card continuation at issuance and still evaluates broader native Peach policies at their existing recovery-effect boundary.
