// Small helpers that turn raw API values into text for people.

const numberFormat = new Intl.NumberFormat(); // 10405 -> "10,405", using the browser's locale

export function formatNumber(value: number): string {
  return numberFormat.format(value);
}

// "2026-12-11T02:13:13+00:00" -> "8:13:13 PM" in the viewer's own time zone.
export function formatTime(iso: string | null): string {
  if (iso === null) return "never";
  return new Date(iso).toLocaleTimeString();
}

// 11.1 -> "11 s", 125 -> "2 min 5 s", 7300 -> "2 h 1 min".
export function formatDuration(seconds: number): string {
  const s = Math.round(seconds);
  if (s < 60) return `${s} s`;
  if (s < 3600) return `${Math.floor(s / 60)} min ${s % 60} s`;
  return `${Math.floor(s / 3600)} h ${Math.floor((s % 3600) / 60)} min`;
}

// "2026-12-10T03:01:02+00:00" -> "Dec 9, 9:01:02 PM". Failures can be days old, so the date matters.
export function formatDateTime(iso: string): string {
  return new Date(iso).toLocaleString(undefined, {
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
    second: "2-digit",
  });
}
