# :thermometer-sun: Telemetry Metrics & Hardware Sensors

LocalTelemetry continuously monitors hardware sensors and displays vitals on the Windows taskbar. You can reorder, toggle, and recolor every metric in Settings.

This page describes supported metrics, overlay labels, calculation modes, and sensor behavior.

![Hardware Monitoring Configuration Interface](/images/monitoring-settings.png)
*Configure active component trackers and telemetry computation modes in Settings -> Monitoring.*

---

## :cpu: CPU Metrics

Processor vitals monitor workload, package temperature, operating clock frequency, and real-time power draw.

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **CPU Usage** | `CPU` | `42%` | Overall processor utilization percentage across all threads |
| **CPU Temp** | `CPU` | `65°C` / `149°F` | CPU package temperature from on-die thermal sensors |
| **CPU Frequency** | `CPU` | `4.35GHz` | Operating clock speed (effective frequency) |
| **CPU Package Power** | `CPU` | `65W` | Real-time processor power consumption in Watts |
| **CPU Fan** | `CPU` | `1800RPM` | Processor cooling fan speed in RPM (when supported) |

### CPU Calculation Modes (Settings -> Monitoring)

- **Clock Mode**:
    - `Average`: Displays the mean clock speed across all active processor cores.
    - `Max Active Core`: Displays the peak frequency of the highest clocked core.
- **Usage Source**:
    - `Overall (Task Manager)`: Global average utilization across all logical threads.
    - `Max Thread (Gaming)`: Utilization of the single highest loaded thread (useful for spotting single-core game bottlenecks).

---

## :gpu: GPU Metrics

Graphics card telemetry tracks GPU core utilization, video memory consumption, core clocks, temperatures, and board power.

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **GPU Usage** | `GPU` | `78%` | Graphics processor utilization percentage |
| **GPU Temp** | `GPU` | `68°C` / `154°F` | GPU core temperature |
| **GPU VRAM Usage** | `GPU` | `4120MB` | Dedicated video memory (VRAM) currently in use |
| **GPU Frequency** | `GPU` | `2150MHz` | Current graphics core clock speed |
| **GPU Power** | `GPU` | `120W` | Total graphics card power draw in Watts |
| **GPU Fan** | `GPU` | `1450RPM` | Graphics card fan speed in RPM (falls back to `%` if the driver omits RPM) |

### GPU Calculation Modes (Settings -> Monitoring)

- **GPU Usage Source**:
    - `Driver (NVML/ADL)`: Queries vendor driver APIs for kernel engine busy time (matches MSI Afterburner).
    - `WDDM (Task Manager)`: Queries the Windows graphics engine scheduler (matches Windows Task Manager).

### Integrated Graphics (iGPU) Telemetry

When no dedicated graphics card is present, LocalTelemetry activates specialized fallbacks:

- **Shared Video Memory**: Queries the WDDM shared memory counter, reporting dynamically allocated shared RAM in MB.
- **On-Die Temperature**: Reports CPU package digital thermal sensor (DTS) temperatures.
- **Integrated GPU Power**: On Intel processors, reads power consumption via RAPL Power Plane 1 MSR (`0x641`).

---

## :memory-stick: RAM (Memory) Metrics

Memory telemetry tracks active system memory consumption and overall capacity utilization.

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **RAM Usage** | `RAM` | `58%` | Percentage of total physical memory currently in use |
| **RAM Used** | `RAM` | `18.5GB` | Active physical memory in Gigabytes |

---

## :hard-drive: Storage (Disk) Metrics

LocalTelemetry detects installed physical drives (NVMe SSDs, SATA SSDs, and HDDs) and tracks active transfer rates.

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **[Drive] Read** | `NVMeR` / `SATAR` / `HDDR` | `250KB/s` / `1.2GB/s` | Active read data throughput for the detected disk |
| **[Drive] Write** | `NVMeW` / `SATAW` / `HDDW` | `14.8MB/s` / `450KB/s` | Active write data throughput for the detected disk |
| **[Drive] Temp** | `NVMeT` / `SATAT` / `HDDT` | `48°C` / `118°F` | Current operating temperature from drive SMART sensors |

### Overlay Disk Labels

- **Single Drive of a Type**: Displays as `NVMeR`, `NVMeW`, and `NVMeT` without numbering.
- **Multiple Drives of the Same Type**: Adds sequential numbering to distinguish drives (for example, `NVMe1R`, `NVMe2R`, `NVMe1T`).
- **Auto-Scaling Speed Units**: Throughput scales automatically to `KB/s`, `MB/s`, or `GB/s`.

---

## :ethernet-port: Network Metrics

Network telemetry monitors real-time transfer rates across your active network adapter alongside session totals.

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **Download** | `DOWN↓` | `1.2MB/s` (or `9.6Mb/s`) | Current incoming network throughput |
| **Upload** | `UP↑` | `350KB/s` (or `2.8Mb/s`) | Current outgoing network throughput |
| **Total Transferred** | `Total` | `14.25GB` | Total data transferred during the current session |

Configure adapter selection and speed units (`Bytes/s` vs `Bits/s`) in **Settings -> Network**.

---

## :battery-charging: Laptop Battery Metrics

On portable devices, LocalTelemetry provides real-time battery power analytics:

| Metric (Settings Name) | Overlay Label | Typical Display | What It Measures |
| :--- | :--- | :--- | :--- |
| **Battery** | `BAT` | `85%` | Remaining battery charge percentage |
| **Charge Rate** | `BAT` | `+45.0W` / `Full` / `-18.5W` | Real-time charging rate (+) or discharging draw (-) in Watts |

### Battery States

- **Charging on AC Power**: Displays incoming charge wattage with a plus sign (e.g. `+45.0W`).
- **Fully Charged**: Displays `Full` once the battery reaches 100% capacity.
- **Discharging on Battery**: Displays real-time power consumption with a minus sign (e.g. `-18.5W`).
- **Desktop Systems**: Battery metrics are automatically hidden when no physical battery is detected.

---

## :fan: Laptop Fan Speeds, GPU Processes & Gaming Metrics

- **Laptop Fan Speeds**: Displays CPU and GPU fan speeds (RPM) on supported laptops.
- **Active GPU Processes**: Lists running applications using your discrete GPU with process name, PID, and VRAM usage.
- **FPS & Frame Times**: Measures live FPS, 1% low, 0.1% low, min/max/avg FPS, frame time (ms), and present mode for the Gaming OSD.
