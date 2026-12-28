import { writable } from 'svelte/store';
import type { Writable } from 'svelte/store';
import type { DiscoveredGameDto, SettingsDto, SystemInfo, TelemetrySnapshotDto, TrafficDay, TrafficTodayPayload, WindowsUsageImportResultPayload } from "./types.ts";

export const settings: Writable<SettingsDto | null> = writable(null);
export const discoveredGames: Writable<DiscoveredGameDto[]> = writable([]);
export const runningProcesses: Writable<string[]> = writable([]);
export const pristineSettings: Writable<string> = writable('');

export const saveStatus: Writable<'idle' | 'saving' | 'saved' | 'error'> = writable('idle');

export const nics: Writable<string[]> = writable([]);

export const activePage: Writable<string> = writable('dashboard');

export const allTrafficHistory: Writable<TrafficDay[]> = writable([]);

export const trafficHistory: Writable<TrafficDay[]> = writable([]);

export const trafficToday: Writable<TrafficTodayPayload> = writable({ downBytes: 0, upBytes: 0 });

export const trafficMonths: Writable<string[]> = writable([]);

export const trafficCache: Map<string, TrafficDay[]> = new Map();

export const importResult: Writable<{ daysImported: number; error?: string } | null> = writable(null);
export const windowsImportResult: Writable<WindowsUsageImportResultPayload | null> = writable(null);

export const systemInfo: Writable<SystemInfo> = writable({} as SystemInfo);

export const telemetrySnapshot: Writable<TelemetrySnapshotDto | null> = writable(null);

export const taskbarSpaceModalOpen: Writable<boolean> = writable(false);
