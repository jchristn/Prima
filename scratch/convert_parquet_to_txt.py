#!/usr/bin/env python
import argparse
import os
import sys

try:
    import pyarrow.parquet as pq
except Exception as exc:
    sys.stderr.write(
        "Missing dependency: pyarrow. Install with: pip install pyarrow\n"
    )
    raise


COMMON_TEXT_COLUMNS = ["text", "TEXT", "Text", "content", "CONTENT"]


def pick_text_column(schema, override):
    if override:
        if override not in schema.names:
            raise ValueError(
                f"Requested text column '{override}' not found. "
                f"Available: {schema.names}"
            )
        return override
    for name in COMMON_TEXT_COLUMNS:
        if name in schema.names:
            return name
    raise ValueError(
        f"Could not infer text column. Available: {schema.names}. "
        "Use --text-column to specify."
    )


def normalize_text(text, normalize_newlines):
    if text is None:
        return ""
    if normalize_newlines:
        return text.replace("\r\n", "\n").replace("\r", "\n")
    return text


def convert_file(path, out_path, text_column, normalize_newlines):
    parquet = pq.ParquetFile(path)
    column = pick_text_column(parquet.schema, text_column)

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8", newline="\n") as out_file:
        for row_group_index in range(parquet.num_row_groups):
            table = parquet.read_row_group(row_group_index, columns=[column])
            for value in table[column].to_pylist():
                text = normalize_text(value, normalize_newlines)
                if text:
                    out_file.write(text)
                    out_file.write("\n\n")


def main():
    parser = argparse.ArgumentParser(
        description="Convert Parquet text datasets to plain .txt files."
    )
    parser.add_argument("inputs", nargs="+", help="Parquet files to convert.")
    parser.add_argument("--out-dir", default="txt_out", help="Output directory.")
    parser.add_argument(
        "--text-column",
        default=None,
        help="Name of the text column (auto-detects common names).",
    )
    parser.add_argument(
        "--normalize-newlines",
        action="store_true",
        help="Normalize CRLF/CR to LF.",
    )
    args = parser.parse_args()

    for input_path in args.inputs:
        base = os.path.basename(input_path)
        out_name = os.path.splitext(base)[0] + ".txt"
        out_path = os.path.join(args.out_dir, out_name)
        convert_file(input_path, out_path, args.text_column, args.normalize_newlines)
        print(f"Wrote {out_path}")


if __name__ == "__main__":
    main()
