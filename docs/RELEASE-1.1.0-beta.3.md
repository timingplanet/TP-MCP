# TP-MCP 1.1.0-beta.3 — Udon runtime and compiler reliability

Unpublished feature-frozen candidate. Public stable 1.0.16 and both VCC indexes remain unchanged. Fixes address actual beta.2 extended live QA findings; beta.3 native retesting remains necessary.

## Changes

- EX-B2-01: Select the exact public instance, non-generic GetProgramVariable(string) returning object. Do not accidentally resolve the generic overload. Runtime scalar type and finite-value checks remain unchanged. Scenario observations use the same path.
- EX-B2-02: A same-domain, hash-matching import receipt with a finished global compiler error observed after dispatch and an idle editor becomes terminal compilation_errors_observed. Status retains compilation_errors and the observed error evidence. A reviewed hash-guarded source repair can proceed immediately. No automatic replay; global compiler events do not establish per-script causal attribution.
- EX-B2-03: Explicit Udon program compilation uses the existing shared deferred main-thread pump instead of delayCall. The session receipt records queued, dispatching, dispatch_returned, rejected_before_dispatch, dispatch_failed_or_unknown, queue_expired or interrupted state. Requests expire before dispatch after 120 seconds; queued jobs are not replayed across a reload and dispatched jobs with no terminal evidence become interrupted_unknown. The permission and compiler-scope checks are re-applied at dispatch. Project context exposes udon_compile_job as well as the legacy pending flag. SDK invocation returning does not prove successful Udon compilation.
- No additional tool groups or actions. Preserve existing compile, import, asset cleanup, package and scene safety guards.

## Native retest

In a licensed disposable Worlds project, compile the exact rebuilt package, run the native InstalledUdonSdkSelectsNonGenericProgramVariableGetter fixture, and reproduce the original scalar observation and scenario assertion in ClientSim. Verify bool/int/float/string values and wrong-type/missing-field rejections. Deliberately introduce a syntax error in a managed fixture, observe the finished error receipt, then immediately repair using the exact hash; prove successful reload and the new runtime result. Verify a stale hash still rejects. Schedule explicit Udon compilation in focused and background editors, inspect receipt transitions, verify cleanup lock release and actual console/SDK evidence. Do not treat a returned dispatch as proof of compilation. Exercise queued permission revocation, expiry and reload without automatic replay where practical.

## Remaining release gates

Extended beta.2 qualification reported 296 passing, 3 failing, 8 partial, 5 blocked, 2 untested and 19 avatar-deferred actions (333 total). Do not silently promote partial or blocked actions to passes. Remaining work includes compatible Sketchfab import, artifact size on a real local build, a registered trusted extension, documented disabled direct Light Volumes actions, ProBuilder direct prefab-edit reference validation, selection readback, positive mixer assignment, native bake cancellation distinction, acknowledgement of genuine interrupted jobs, and separate Avatar SDK qualification. Preserve raw transport and runtime branch testing requirements.

## Future compatibility

Unity 2022.3 remains the validated editor baseline. Unity 6 support requires a separate native SDK and optional-integration qualification pass. Soba support is planned when publicly documented SDK APIs are available; preserve UdonSharp support alongside it. Neither is claimed by this beta.
