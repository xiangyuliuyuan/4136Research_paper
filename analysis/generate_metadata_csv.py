# -*- coding: utf-8 -*-
"""Generate static metadata CSVs from sentence/queries.json + documents.json:
   - query_metadata.csv (query definitions, standard relevance, BM25 parameters, fixed result order)
   - document_metadata.csv (document full text, title, word count)
Written to the Raw_data directory (one-time, does not vary across participants)."""
import json
import csv
import os

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\sentence"
OUT = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\Raw_data1\Static metadata"

QUERY_TYPES = {"QA": "memory-only", "QB": "unseen-only", "QC": "mixed", "QD": "weak-relevant"}

with open(os.path.join(BASE, "queries.json"), encoding="utf-8") as f:
    queries = json.load(f)
with open(os.path.join(BASE, "documents.json"), encoding="utf-8") as f:
    documents = json.load(f)  # {id: {title, body, summary}}

os.makedirs(OUT, exist_ok=True)

# ---- query_metadata.csv ----
with open(os.path.join(OUT, "query_metadata.csv"), "w", newline="", encoding="utf-8") as f:
    w = csv.writer(f)
    w.writerow(["queryId", "queryText", "standardRelevantDocumentIDs", "queryType", "bm25Parameters", "resultListOrder"])
    for q in queries:
        qid = q["queryId"]
        std_ids = ",".join(q["standardRelevantDocumentIDs"])
        qtype = QUERY_TYPES.get(qid, "")
        bm25_params = json.dumps({"k1": 1.5, "b": 0.75}, ensure_ascii=False)
        result_order = json.dumps(
            [{"rank": i + 1, "docId": it["documentID"], "standardRelevance": 1 if it["documentID"] in q["standardRelevantDocumentIDs"] else 0}
             for i, it in enumerate(q["bm25Top10"])],
            ensure_ascii=False)
        w.writerow([qid, q["queryText"], std_ids, qtype, bm25_params, result_order])

# ---- document_metadata.csv ----
with open(os.path.join(OUT, "document_metadata.csv"), "w", newline="", encoding="utf-8") as f:
    w = csv.writer(f)
    w.writerow(["documentID", "title", "summary", "body", "wordCount"])
    for d in sorted(documents):
        doc = documents[d]
        w.writerow([d, doc.get("title", ""), doc.get("summary", ""), doc.get("body", ""), len(doc.get("body", "").split())])

print("已生成 query_metadata.csv + document_metadata.csv ->", OUT)
