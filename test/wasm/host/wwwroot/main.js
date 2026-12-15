// Browser entry (the threaded cell, which Node can't run). util/wasm/run.py reads the console from Chrome's log for the DEC-TEST-EXIT sentinel that Main prints last; arguments come from the page's query string.
import { dotnet } from './_framework/dotnet.js';

// A crash on the worker running managed code (a stack overflow, a runtime abort) never reaches Main's sentinel; this ends the run instead of leaving the driver waiting.
function hostFailure(what) {
    console.log(`HOST FAILURE: ${what}`);
    console.log('DEC-TEST-EXIT:1');
}
window.addEventListener('error', event => hostFailure(event.message || event.error || 'error event'));
window.addEventListener('unhandledrejection', event => hostFailure(event.reason));

try {
    // A thread started with no worker ready deadlocks silently, so the pool is filled before Main runs. The threading tests start a thread per core (Environment.ProcessorCount is navigator.hardwareConcurrency here) on top of the runtime's own and Parallel's, so the pool scales with the core count.
    const pool = Math.max(16, 2 * (navigator.hardwareConcurrency || 4) + 8);
    await dotnet.withConfig({ pthreadPoolInitialSize: pool }).withApplicationArgumentsFromQuery().runMain();
} catch (e) {
    hostFailure(e);
}
