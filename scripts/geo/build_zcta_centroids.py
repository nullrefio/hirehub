#!/usr/bin/env python3
"""Builds Nullref.HireHub.Geo/Data/zcta-centroids.csv.gz from the Census ZCTA Gazetteer.

Usage (run from anywhere; keep the download in its own empty folder, never run this inside it):
    python3 -I scripts/geo/build_zcta_centroids.py <2026_Gaz_zcta_national.zip | .txt> [output.csv.gz]

The default output is src/Nullref.HireHub.Geo/Data/zcta-centroids.csv.gz.
The Gazetteer is pipe-delimited in the 2026 vintage (older vintages are tab-delimited): the delimiter is detected
from the header and the columns are found by name (GEOID, INTPTLAT, INTPTLONG). Output is sorted by GEOID, five
decimals, gzip with mtime 0 so a rebuild from the same input is byte-identical.
"""
import gzip
import io
import os
import re
import sys
import zipfile
from datetime import date

URL = ("https://www2.census.gov/geo/docs/maps-data/data/gazetteer/2026_Gazetteer/"
       "2026_Gaz_zcta_national.zip")


def read_text(path):
    if path.lower().endswith(".zip"):
        with zipfile.ZipFile(path) as z:
            names = [n for n in z.namelist() if n.lower().endswith(".txt")]
            if len(names) != 1:
                sys.exit("expected exactly one .txt in the zip, found %d" % len(names))
            return names[0], z.read(names[0]).decode("utf-8-sig")
    with open(path, "rb") as f:
        return os.path.basename(path), f.read().decode("utf-8-sig")


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    src = sys.argv[1]
    here = os.path.dirname(os.path.abspath(__file__))
    if len(sys.argv) > 2:
        out = sys.argv[2]
    else:
        # repo layout is <root>/scripts/geo and <root>/src/Nullref.HireHub.Geo
        # (the container copy has the script under src/scripts/geo, so also look one level up).
        out = None
        for rel in (("..", "..", "src"), ("..", "..")):
            proj = os.path.normpath(os.path.join(here, *rel, "Nullref.HireHub.Geo"))
            if os.path.isdir(proj):
                out = os.path.join(proj, "Data", "zcta-centroids.csv.gz")
                break
        if out is None:
            sys.exit("Nullref.HireHub.Geo not found; pass the output path as the second argument")
    name, text = read_text(src)
    lines = [l for l in text.splitlines() if l.strip()]
    header = lines[0]
    delim = "|" if "|" in header else "\t"
    cols = [c.strip() for c in header.split(delim)]
    try:
        ig, ila, ilo = cols.index("GEOID"), cols.index("INTPTLAT"), cols.index("INTPTLONG")
    except ValueError:
        sys.exit("header lacks GEOID/INTPTLAT/INTPTLONG: %r" % cols)
    rows = {}
    for line in lines[1:]:
        p = [x.strip() for x in line.split(delim)]
        geoid = p[ig]
        if not re.fullmatch(r"\d{5}", geoid):
            sys.exit("bad GEOID %r" % geoid)
        if geoid in rows:
            sys.exit("duplicate GEOID %s" % geoid)
        lat, lon = float(p[ila]), float(p[ilo])
        if not (-90 <= lat <= 90 and -180 <= lon <= 180):
            sys.exit("out of range point for %s" % geoid)
        rows[geoid] = "%s,%.5f,%.5f" % (geoid, lat, lon)
    body = "\n".join(rows[k] for k in sorted(rows)) + "\n"
    head = "# source=%s url=%s rows=%d built=%s\n" % (name, URL, len(rows), date.today().isoformat())
    os.makedirs(os.path.dirname(out), exist_ok=True)
    raw = io.BytesIO()
    with gzip.GzipFile(fileobj=raw, mode="wb", mtime=0, compresslevel=9) as g:
        g.write((head + body).encode("utf-8"))
    with open(out, "wb") as f:
        f.write(raw.getvalue())
    print("wrote %s: %d rows, %d bytes" % (out, len(rows), len(raw.getvalue())))


if __name__ == "__main__":
    main()
