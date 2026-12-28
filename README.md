Supplementary code and data for the paper:

This is the complete project export (Unity source, all raw data, all
processed data, and the offline analysis pipeline).

## Repository structure

```
.
├── unity/               # Full Unity project (PICO 4, Unity 2022.3.53f1c1)
│   ├── Assets/          # scripts, scenes, prefabs, models, art packs
│   ├── Packages/
│   ├── ProjectSettings/
│   ├── PICO Unity Integration SDK-3.4.0-20260226/   # bundled SDK
│   └── Unity Live Preview Plugin-1.0.5-20250211/
├── analysis/            # offline analysis pipeline (Python)
├── data/
│   ├── raw/             # Raw_data1 — the 20-participant dataset used in the paper
│   └── processed/       # cleaned_data, fixations (I-VT), features,
│                        # metrics (MRR/MAP), reports, figures
```

## Offline analysis

Analysis scripts live in `analysis/` and read `data/raw/Raw_data1`, writing
results to `data/processed/`. Key scripts:

- `fixation_detection.py` — I-VT fixation detection (30°/s, 100 ms)
- `compute_bm25_v4.py` — BM25 baseline scoring
- `build_gaze_boost.py` — gaze-based re-ranking (BM25 × gaze boost)
- `evaluate_retrieval.py` — MRR / MAP
- `extract_reading_gaze_features.py` — per-word fixation density
- `visualize_h*.py` — paper figures

Requirements: Python 3 with `pandas`, `numpy`, `scipy`, `matplotlib`.
Note: several scripts hard-code absolute paths to the original working
directory (adjust the hard-coded paths in each script to your local layout); update them to your local paths before running.

## Unity

Open the `unity/` folder with **Unity 2022.3.53f1c1**. The PICO SDK and Live
Preview plugin are bundled and referenced by *relative* `file:` paths in
`Packages/manifest.json` (`file:../PICO Unity Integration SDK-3.4.0-20260226`),
so they resolve automatically as long as you keep the folder layout intact.

Standard `com.unity.*` packages are fetched from Unity's registry on first
open (internet required). In the Editor, eye tracking falls back to a simulated
gaze (camera forward direction); real eye tracking requires a PICO headset with
a built-in eye-tracking module (PICO 4 Pro / PICO 4 Enterprise), Android Build
Support, developer mode, and an ADB connection.

## Real-device deployment (PICO headset)

To run on a physical PICO headset with real eye tracking:

1. **Hardware** — use a PICO headset with a built-in eye-tracking module
   (PICO 4 Pro or PICO 4 Enterprise; the standard PICO 4 has no eye tracking).
2. **Android Build Support** — install the Android SDK / NDK / JDK modules in
   Unity Hub for Unity 2022.3.53f1c1.
3. **Developer mode** — enable developer mode on the headset via the PICO
   developer console.
4. **ADB** — connect the headset to the PC over USB and confirm `adb devices`
   lists it.
5. **Build** — File → Build Settings → switch platform to **Android** → Build
   APK.
6. **Install & run** — `adb install <app>.apk`, then launch the app on the
   headset.

> In the Editor, eye tracking is simulated (camera-forward gaze); real gaze
> data is only available on the headset.
