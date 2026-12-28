#!/usr/bin/env python3
"""Compare final per-frame hashes from two or more .hash.jsonl recordings."""

import argparse
import json
import sys
from pathlib import Path

FORMAT_VERSION = 1
IGNORED_CONFIGURATION_KEYS = {"HashRecording"}


class HashLogError(ValueError):
    pass


def load_log(path):
    header = None
    frames = []
    previous_execution = -1
    with Path(path).open("r", encoding="utf-8-sig") as source:
        for line_number, line in enumerate(source, start=1):
            if not line.strip():
                continue
            try:
                record = json.loads(line)
            except json.JSONDecodeError as error:
                raise HashLogError(f"{path}:{line_number}: invalid JSON: {error}") from error

            kind = record.get("Kind")
            if kind == "header":
                if header is not None or frames:
                    raise HashLogError(f"{path}:{line_number}: misplaced duplicate header")
                header = record.get("Header")
                if not isinstance(header, dict):
                    raise HashLogError(f"{path}:{line_number}: missing header")
                if header.get("FormatVersion") != FORMAT_VERSION:
                    raise HashLogError(f"{path}:{line_number}: unsupported format version")
                if not header.get("Endpoint") or not header.get("RunId"):
                    raise HashLogError(f"{path}:{line_number}: incomplete endpoint metadata")
                if not isinstance(header.get("Configuration"), dict):
                    raise HashLogError(f"{path}:{line_number}: missing configuration")
                continue

            if header is None or kind != "frame":
                raise HashLogError(f"{path}:{line_number}: unknown or misplaced record")
            required = ("Frame", "Hash", "IsReplay", "RollbackIndex", "ExecutionIndex")
            if any(key not in record for key in required):
                raise HashLogError(f"{path}:{line_number}: incomplete frame record")
            execution = record["ExecutionIndex"]
            if not isinstance(execution, int) or execution <= previous_execution:
                raise HashLogError(f"{path}:{line_number}: execution indices must increase")
            previous_execution = execution
            frames.append(record)

    if header is None:
        raise HashLogError(f"{path}: missing header")
    return {"path": str(path), "header": header, "frames": frames}


def final_hashes(log):
    result = {}
    for frame in log["frames"]:
        result[int(frame["Frame"])] = str(frame["Hash"]).lower()
    return result


def compare(logs):
    endpoints = [log["header"]["Endpoint"] for log in logs]
    if len(set(endpoints)) != len(endpoints):
        raise HashLogError("Each log must have a unique Endpoint value")

    metadata_issues = []
    configurations = [log["header"]["Configuration"] for log in logs]
    configuration_keys = sorted(set().union(*(config.keys() for config in configurations)))
    for key in configuration_keys:
        if key in IGNORED_CONFIGURATION_KEYS:
            continue
        values = [config.get(key) for config in configurations]
        canonical = [json.dumps(value, ensure_ascii=False, sort_keys=True) for value in values]
        if len(set(canonical)) > 1:
            metadata_issues.append({"Name": key, "Values": values})

    final_by_endpoint = [final_hashes(log) for log in logs]
    all_frames = sorted(set().union(*(hashes.keys() for hashes in final_by_endpoint)))
    frames = []
    for frame in all_frames:
        hashes = [hashes.get(frame) for hashes in final_by_endpoint]
        first = hashes[0]
        match = first is not None and all(value == first for value in hashes[1:])
        frames.append({
            "Frame": frame,
            "Hashes": dict(zip(endpoints, hashes)),
            "IsMatch": match,
        })

    first_divergence = next((frame for frame in frames if not frame["IsMatch"]), None)
    return {
        "AreEqual": not metadata_issues and first_divergence is None,
        "Endpoints": endpoints,
        "MetadataIssues": metadata_issues,
        "ComparedFrameCount": len(frames),
        "FirstDivergence": first_divergence,
        "Frames": frames,
    }


def print_summary(report):
    status = "MATCH" if report["AreEqual"] else "MISMATCH"
    print(f"{status}: {len(report['Endpoints'])} endpoints, {report['ComparedFrameCount']} frames")
    print("Endpoints: " + ", ".join(report["Endpoints"]))
    for issue in report["MetadataIssues"]:
        print(f"Configuration mismatch {issue['Name']}: {issue['Values']}")
    divergence = report["FirstDivergence"]
    if divergence is not None:
        print(f"First divergent frame: {divergence['Frame']}")
        for endpoint, value in divergence["Hashes"].items():
            print(f"  {endpoint}: {value if value is not None else '<missing>'}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", help="two or more .hash.jsonl files")
    parser.add_argument("--output", help="write the complete comparison report as JSON")
    args = parser.parse_args()
    if len(args.logs) < 2:
        parser.error("at least two log files are required")

    try:
        report = compare([load_log(path) for path in args.logs])
        print_summary(report)
        if args.output:
            output = Path(args.output)
            output.parent.mkdir(parents=True, exist_ok=True)
            output.write_text(
                json.dumps(report, ensure_ascii=False, indent=2) + "\n",
                encoding="utf-8",
            )
            print(f"Report: {output.resolve()}")
        return 0 if report["AreEqual"] else 1
    except (OSError, HashLogError) as error:
        print(f"ERROR: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
