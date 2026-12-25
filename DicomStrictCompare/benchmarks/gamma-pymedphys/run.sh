#!/bin/bash
# run.sh <doses folder> <name> <criteria>: both programs on every pair, into <name>-pymedphys.tsv and <name>-dsc.tsv, then compared.
doses=$(realpath "$1"); cd "$(dirname "$0")" || exit 1
uv run --no-project --python 3.12 --with pymedphys==0.41.0 --with pydicom --with scipy --with numba \
  python -I gamma_pymedphys.py "$doses" pairs.tsv "$2-pymedphys.tsv" "$3" &
dotnet run -c Release gamma_dsc.cs -- "$doses" pairs.tsv "$2-dsc.tsv" "$3"
wait
cmp "$2-pymedphys.tsv" "$2-dsc.tsv" && echo "Identical counts in all $(wc -l < "$2-dsc.tsv") cases"
