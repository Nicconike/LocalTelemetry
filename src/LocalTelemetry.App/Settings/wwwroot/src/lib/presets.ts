export const compactMetrics: string[] = [
    "cpu_pct",
    "gpu_pct",
    "ram_pct",
    "gpu_vram",
    "net_down",
    "net_up",
];

export const microMetrics: string[] = [
    "cpu_pct",
    "gpu_pct",
    "ram_pct",
    "net_down",
];

export function toColumns(flatList: string[]): string[][] {
    const cols: string[][] = [];
    for (let i = 0; i < flatList.length; i += 2) {
        if (i + 1 < flatList.length) {
            cols.push([flatList[i], flatList[i + 1]]);
        } else {
            cols.push([flatList[i]]);
        }
    }
    return cols;
}
