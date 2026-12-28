# -*- coding: utf-8 -*-
"""Multi-sample analysis pipeline orchestrator: consolidates all steps into named functions that can be run repeatedly.
After new participant data is added to Raw_data/, simply run `python Tools/pipeline.py` to rerun the whole pipeline end to end.

Named functions (corresponding to the analysis framework):
  clean_all_data()              Step 1 cleaning
  extract_reading_features()    Step 2 fixation + Step 3 document eye-movement features
  build_gaze_boost()            Step 4 gaze boost
  extract_search_aoi_features() Step 6 Scene 5 result-entry eye-movement features
  evaluate_retrieval()          Step 5 retrieval evaluation (multi-subject: aggregated per participant)
  compute_sart_stroop_indices() Step 7 attention covariates (z-standardized, applied when N>=2)
  build_summary()               Step 7 summary wide table
  run_all()                     run everything in order

All underlying scripts already process data grouped by participantID, so they natively support multiple subjects.
"""
import os
import subprocess
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
TOOLS = os.path.join(BASE, "Tools")

# step name -> script file name (in dependency order)
STEPS = {
    "clean": "clean_data.py",
    "verify": "verify_data.py",
    "speed": "compute_speed.py",
    "fixation": "fixation_detection.py",
    "reading_features": "extract_reading_gaze_features.py",
    "gaze_boost": "build_gaze_boost.py",
    "search_aoi": "extract_search_aoi_features.py",
    "retrieval_eval": "evaluate_retrieval.py",
    "summary": "build_single_subject_summary.py",
    "attention_indices": "attention_indices.py",
    "cultural_analysis": "cultural_analysis.py",
}


def run_step(name):
    script = os.path.join(TOOLS, STEPS[name])
    print(f"\n{'=' * 66}\n[管线] {name}  ->  {STEPS[name]}\n{'=' * 66}")
    r = subprocess.run([sys.executable, script], cwd=BASE)
    if r.returncode != 0:
        raise RuntimeError(f"步骤 {name} 失败（退出码 {r.returncode}），已中止。")
    return r.returncode


def clean_all_data():
    run_step("clean")
    run_step("verify")


def extract_reading_features():
    run_step("speed")
    run_step("fixation")
    run_step("reading_features")


def build_gaze_boost():
    run_step("gaze_boost")


def extract_search_aoi_features():
    run_step("search_aoi")


def evaluate_retrieval():
    run_step("retrieval_eval")


def compute_sart_stroop_indices():
    # Attention covariates (SART composite z-index, Stroop index) are computed together in the summary step;
    # for the function bodies see compute_sart_index / compute_stroop_index in build_single_subject_summary.py.
    from build_single_subject_summary import compute_sart_index, compute_stroop_index  # noqa: F401
    print("[注意协变量] compute_sart_index / compute_stroop_index 可导入（由汇总步骤调用）。")


def build_summary():
    run_step("summary")


def run_all():
    for name in STEPS:
        run_step(name)
    print("\n✅ 全管线完成。")


if __name__ == "__main__":
    import argparse
    p = argparse.ArgumentParser(description="多样本分析管线")
    p.add_argument("--steps", nargs="*", default=None,
                   help="指定步骤（默认全部）：clean verify speed fixation reading_features "
                        "gaze_boost search_aoi retrieval_eval summary")
    args = p.parse_args()
    names = args.steps if args.steps else list(STEPS)
    for n in names:
        if n not in STEPS:
            print(f"[跳过] 未知步骤 {n}")
            continue
        run_step(n)
    print("\n✅ 完成。")
