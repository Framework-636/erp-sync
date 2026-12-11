import { useEffect, useRef, useState } from "react";

export interface PollingResult<T> {
  data: T | undefined; // the latest good answer (kept if a later call fails)
  error: string | undefined; // why the latest call failed, or undefined if it worked
  updatedAt: Date | undefined; // when "data" last arrived
}

/**
 * Calls `load` now, then again `intervalMs` after each call finishes, for as long as the
 * component is on the page. A "hook" is a function starting with "use" that a component
 * calls to get React features (here: state that survives re-renders, and a timer).
 */
export function usePolling<T>(
  load: (signal: AbortSignal) => Promise<T>,
  intervalMs: number,
): PollingResult<T> {
  const [result, setResult] = useState<PollingResult<T>>({
    data: undefined,
    error: undefined,
    updatedAt: undefined,
  });

  // Keep the latest `load` in a ref so the timer below doesn't restart every render.
  const loadRef = useRef(load);
  useEffect(() => {
    loadRef.current = load;
  });

  useEffect(() => {
    // AbortController cancels a fetch that's still running when the component goes away.
    const controller = new AbortController();
    let timer: ReturnType<typeof setTimeout> | undefined;

    async function tick() {
      try {
        const data = await loadRef.current(controller.signal);
        setResult({ data, error: undefined, updatedAt: new Date() });
      } catch (err) {
        if (controller.signal.aborted) return; // we're leaving the page: not a real error
        const message = err instanceof Error ? err.message : String(err);
        // `prev =>` updates from the previous state, so the last good data stays on screen.
        setResult((prev) => ({ ...prev, error: message }));
      }
      // Wait *after* each call finishes, so a slow API never gets a pile-up of requests.
      if (!controller.signal.aborted) {
        timer = setTimeout(tick, intervalMs);
      }
    }

    tick();

    // The cleanup function: React runs it when the component leaves the page.
    return () => {
      controller.abort();
      clearTimeout(timer);
    };
  }, [intervalMs]);

  return result;
}
