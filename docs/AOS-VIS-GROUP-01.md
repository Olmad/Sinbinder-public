# AOS visibility sprint — group decisions (VIS-GROUP-01)

Base: 2ecaaceefd28314b3d3472b707d7c67adabb53bb (PR #50, staged only).
No scoring, command execution, save or soul changes. Existing group portrait priority: refusal, blocked passage, hesitation, first living friendly warrior. Group summary distinguishes pending, independent choice and blocked passage. Author-approved calm wording combines matching and unordered warriors; neither implies physical execution. Court remains single-warrior only. Traits/kin line is preserved.

## Acceptance matrix (Unity, not yet run)
- Select 2–5 living allies, one refusal and one blocked route: refusal portrait; blocked ally named in group.
- Remove refusing ally: blocked portrait; hesitation next.
- Issue fresh order: prior verdict not reused.
- Clear command: calm count, no suggestion of obedience. Recently cleared blocked order remains explicitly visible.
- Order attack and autonomous attack matches: calm count, not completion.
- Select mixed dead/enemy/hero/own living units: only living friendly warriors enter group count.
- U with group selected: existing one-warrior feedback; single selection retains Court shortcut.
- RU/EN, 1280x720 and 1920x1080, five different states and long names; check clipping.
- Check existing author-approved trait and kin text remains visible.
- Compare same seed and order state on baseline and candidate: only presentation should differ.

## VIS-HOVER-02
Hover must not replay a cancelled order as a current intention, including its whisper and scales. Fresh vote text explicitly labels intention, not outcome. Check cancellation before next tick, next independent decision, new order pending, blocked order precedence, neutral attitude and whisper in RU/EN. No executor changes. Unity pending.

## VIS-EXEC-03: observation receipts
Read-only per runtime warrior: latest attempt for the exact voted action/revision and separate last factual effect. Movement/attack/skill requests are not success. Only accepted GatherLoot, real redirected hit, and actual HP subtraction record effects. No new memory/reputation/AI/serialization. Enemy/hidden target names are not exposed. A delayed hit can update the effect without being attributed to a later vote. Test matrix: wounded ally dies/heals before approach; guard already occupied; watch expires without hit; real interception; repeated intercepted hit without new credit; full pack rejects loot; retry; attack fallback to loot; blocked path; new order during refusal delay; arrow lands after vote changes; zero/blocked damage; RU/EN tooltip layout. Not all actions have outcome instrumentation; skills and movement are requests only. Unity pending.

Follow-up: preserve the existing loot negative guard including its early return before receipts/memory/deeds; HP receipt requires actual decrease. Camp movement requests are recorded without claiming arrival. The last result is runtime-only and intentionally not linked to a particular vote; verify no tooltip clipping with both attempt and effect.

Origin follow-up: a monotonic per-wrapper vote token is captured when loot transfer begins and when a rescue watch is first installed. Renewal of an already active watch retains the original token. The receipt distinguishes current vote, previous vote, and observed result with unknown origin; normal damage has no claimed vote provenance. Verify repeat same-revision SaveAlly, replacement by a new watch, and attack fallback loot with no Loot token. No extra rescue credit is awarded.

## VIS-ORDER-04: actual order endings and decision journal
Movement completion uses original distance/arrived/timeout conditions, classifies reached/blocked/short without changing the clear condition. Attack dead/broken versus unavailable is distinguished, never asserts the warrior killed the target. Bounded receipt stays visible after clear until a new command. Hold/defend/attack/patrol show requests, not success. Live vote journal uses a decision-specific formatter; historical replay formatter unchanged. Test same input on baseline and candidate, movement exactly inside/outside reach, blocked/short, attack destroyed object vs confirmed death, new order/cancel, revision wrap, defend with/without target, RU/EN. Unity not yet run.

CI follow-up: legacy idle source assertion replaced with a narrower check of the actual Idle branch, its stop call and missing mover case. This preserves the original negative guard and avoids accepting a stop elsewhere. Compact whisper wording no longer asserts completed execution. Avoid duplicating the same blocked ending in hover.

## VIS-PERSON-05: trait and memory visibility
Capture only contributions actually applied inside the original Traits.Apply call, separate from the 13-voice ledger. No recalculation, no change to weights or candidates. Hover shows one strongest relevant individual contribution (not proof of decisive cause), using the natural vote, only for player warriors and current valid context. Social memory reuses the conversation's real-memory selector and strict visible body+person identity guard; no invented name or empty fallback in hover. Bench assertions: same scores with/without witness, exact positive/negative, muted, absent candidate, false predicate. Unity matrix: oath/nag, order change, whispered obedience, missing/ambiguous/hidden remembered person, multiple memories, tooltip height RU/EN. No full personality redesign or memory persistence change.

Follow-up: net same trait/action adjustments before selecting a visible contribution; cancelled contributions do not masquerade as cause. Read Memory judge's actual captured ballot independently of strongest surviving social memory. When that memory identifies one unambiguous visible living ally, optionally display the signed aggregate of the existing directed relationship (no new class or reciprocal claim). Existing conversation remains unchanged by default. Bench and real MemoryProcessor relationship tests added. Unity hover layout pending.

Expedition harness compatibility: the contribution record lives alongside Decision, already linked by both the real-AOS expedition harness and trait bench. The existing no-perk adapter accepts the optional witness argument without fabricating contributions. This fixes compilation, not a claim of trait coverage in the expedition shim.

## VIS-READ-06: progressive hover
Normal allied hover shows verdict/cause, obstacle, advice, attempt and current result first. After 1.25s on the same warrior it adds scales, trait/memory votes, historical receipt, social memory and equipment. Unscaled clock, reset on target changes/modal hiding/sturdy; tutorial hold, neutral attitudes and pinned QA remain detailed. No new key binding. Verify dwell at 0/1.25s, moving between warriors, modal, pause, stale order, RU/EN and 720p/1080p. Previous expedition failure: BoardRealAosExtras adapter now accepts optional contribution witness, keeps scene-context counters intact.

Follow-up: short hover skips scales calculation entirely, and dream tutorial always stays expanded. Selected strip shows actual current effect first, otherwise attempt, only for autonomous/matching votes; refusal advice keeps its slot. Shared vocabulary, no historical result attached to latest vote. Check 15-warrior selections, long RU/EN text and UI clipping in Unity.

## VIS-TEACH-07: first order and actual vote contrast
Use exact first-order revision, one optional feedback per first order; pending never credits stale vote, separate refusal, hesitation, matching, independent. Existing 3.5s timeout and progression unchanged. Tooltip suggestion only when enabled. Dream Court and retest name a voice from captured ballot (fallback recorded decisive/top voice only), not a new tally. Review hint only after actual first Court completion, uses remapped key. Refusal lesson adds review hint to existing advice. No added forced lesson or Death God dialogue. Test RU/EN, rapid replacement, immediate clear, no vote, declined review, disabled tooltips, first Court missing rig, remapped review. Unity pending.

Forecast follow-up: retest remains available if the Court failed, but teaching/forecast gate requires a genuinely completed Court. Retest guide explains that the scales are a forecast, not a guarantee. Tests cover success, missing Court and wrong stage. No new progression gate.

## VIS-JOURNAL-08: outcome entries
Order ending is written after actual clear with exact revision and only for visible player warrior; no repeat from cleared command. Accepted loot after normal memory/deed work produces a factual entry, using same classifier as receipt. No journal spam from raw hits or rescue duplication: existing Bodyguard writes interceptions and credit notices. No new gameplay side effects or changes to replay narrative. Unity pending; check 15 units, repeated loot/refusal, fog, no log setting, missing log, arrival/block/target lost.

Follow-up: live journal only autoscrolls when already at the bottom (or first entry / pending same-frame follow). Reading above the live edge no longer explicitly jumps to bottom. Hidden or disabled journal is not raycast-interactive. Existing 200-entry display retention and history unchanged; Unity test must check layout-induced scroll movement, long lists, same-frame bursts and toggling clarity. No claim of pixel-exact anchoring when old entries are trimmed.

## VIS-HISTORY-09: autonomous choice episodes
Bounded six-entry newest-first runtime history. Contiguous autonomous same action/hesitation ticks form one episode; ordered votes, ordinary Idle, skipped token and non-player votes break it. First choice/reason captured at the actual initial vote, not recalculated; stored localized text retains original language until a new episode. Only effects with a real recorded originating vote token in a retained episode update its outcome; unknown/delayed evicted effects remain unassigned. GearPanel selected-warrior button opens read-only history with existing pause/close ownership, no new modal/key. Not persisted across scene/respawn/save; not a full autonomous Court; no gameplay changes. Unity verify layout 720/1080 RU/EN, chest/bag/conversation/gear transitions, hidden/dead/changed-team unit, 15 warriors, rapid ticks and delayed rescue, missing outcome. Tests pure history and source wiring.

Follow-up: exact command revision also breaks a contiguous episode (covers issue/cancel without intervening vote). Store the latest synchronous attempt using exact current vote token; when no correlated result exists, show attempt and explicitly unknown outcome. Missing reason is labelled, not invented. No new mechanics or saved history. Existing evidence remains attached to older episode after revision change.

## VIS-REL-10: directed relationships
Separate read-only tab on existing GearPanel. Six visible living allied comrades per page; all reachable via pagination. Same vivid projected memories and signed strength as AOS, no new friendship thresholds or reciprocal claim. Strict unique live body/person (including hidden competitors) and exact stable identity; if legacy/mismatched record would contaminate aggregate, label unknown while retaining verified memories. Positive and negative strongest social events shown independently, other actual memories acknowledged without fabricated story. No data when none known, no save/AI changes. Test pair mixed signs, no memory, body reuse, legacy, missing identity; Unity check 15 warriors, paging, RU/EN, transitions, current pause and layout. This is a summary, not full event timeline.
