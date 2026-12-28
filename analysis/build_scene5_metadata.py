# -*- coding: utf-8 -*-
"""Generate Scene 5 metadata: document_metadata.csv (M1-M3 + D1-D20, with culture/theme labels) + query_metadata.csv (4 queries, result lists of 5 relevant + 5 irrelevant)."""
import json
import math
import re
import os
from collections import Counter

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
SM = os.path.join(BASE, "Raw_data1", "Static metadata")

# document -> (culture, theme); M are multi-country, primary label set to General (boost fixed at 1.0, to be confirmed)
doc_meta = {
    "M1": ("General", "SH"), "M2": ("General", "FT"), "M3": ("General", "Edu"),
    "D1": ("CN", "SH"), "D2": ("CN", "FT"), "D3": ("CN", "Edu"), "D4": ("CN", "Other"), "D5": ("CN", "Other"),
    "D6": ("UK", "SH"), "D7": ("UK", "FT"), "D8": ("UK", "Edu"), "D9": ("UK", "Edu"), "D10": ("UK", "Other"),
    "D11": ("MY", "SH"), "D12": ("MY", "FT"), "D13": ("MY", "Edu"), "D14": ("MY", "Other"), "D15": ("MY", "Other"),
    "D16": ("ID", "SH"), "D17": ("ID", "FT"), "D18": ("ID", "Edu"), "D19": ("ID", "Edu"), "D20": ("ID", "FT"),
}

doc_title = {
    "M1": "Social Harmony", "M2": "Festival Traditions", "M3": "Cultural Views on Education",
    "D1": "Social Conventions", "D2": "Seasonal Family Gatherings", "D3": "Educational Thinking",
    "D4": "Cultural Development", "D5": "Cultural Art Forms",
    "D6": "Public Politeness", "D7": "Community Celebrations", "D8": "Classroom Culture",
    "D9": "School Values", "D10": "Folk Traditions",
    "D11": "Multicultural Tolerance", "D12": "Open-House Celebration", "D13": "School Activities",
    "D14": "Traditional Games", "D15": "Cultural Heritage",
    "D16": "Unity in Diversity", "D17": "Communal Assistance", "D18": "School Materials",
    "D19": "Performance Arts", "D20": "Festive Rituals",
}

documents = {
    "M1": "Chinese social interaction is shaped by the long-standing value of interpersonal harmony and the concept of face. People tend to avoid direct confrontation and prefer tactful, indirect expressions to protect the dignity of all parties. These unwritten social norms still guide daily communication in both urban and rural communities. In the United Kingdom, social harmony relies heavily on implicit politeness and respect for personal privacy. Widely accepted behaviours such as orderly queuing reflect the expectation that individuals should maintain comfortable boundaries. This quiet restraint helps strangers coexist without unnecessary conflict in public spaces. Malaysia's multi-ethnic society builds social harmony through mutual respect across diverse ethnic and religious groups. Local people are mindful of different customs and beliefs, choosing careful wording to avoid causing offence. This shared awareness helps sustain peaceful daily interaction in mixed neighbourhoods.",
    "M2": "Festive customs across Indonesia vary widely from island to island, yet most celebrations prioritise community involvement. Rituals may blend ancestral beliefs with Islamic, Hindu or local folk traditions. Communal dances and shared feasts often bring large groups of residents together for collective celebration. For many Chinese families, the Lunar New Year remains the most meaningful festival. Its core is family reunion: relatives travel long distances to gather, share meals and exchange good wishes. Red decorations and festive couplets carry traditional symbolic hopes for health and prosperity. British traditional festivals are usually low-key and flexible, without rigid formal ceremonies. Events including Bonfire Night and local village fairs combine inherited folk customs with casual leisure. Many people separate public community activities from quiet private family time.",
    "M3": "Malaysian school education places strong emphasis on racial and religious harmony. Teachers encourage students to respect peers from different cultural backgrounds and learn to cooperate thoughtfully. This multicultural awareness is embedded in regular classroom activities. Indonesian education balances respect for instructors, group collaboration and cultural diversity. School curricula introduce students to local languages and regional traditions. Peer assistance is promoted as an essential social skill alongside academic knowledge. Across many modern societies, education serves not only to transfer knowledge but also to pass on shared social values. While specific rules and customs differ, most systems aim to prepare young people to communicate politely and cooperate well within their communities.",
    "D1": "Many local social conventions encourage people to preserve good interpersonal relationships rather than stating disagreement openly. Such unspoken rules have developed over centuries and still shape casual conversations between acquaintances.",
    "D2": "Seasonal family gatherings carry deep symbolic meaning. Family members travel from distant cities to reunite, preparing traditional food and exchanging wishes for well-being in the coming cycle.",
    "D3": "Traditional educational thinking places consistent effort and respect for educators at its centre. Families commonly regard steady, repeated practice as a reliable path toward long-term academic progress.",
    "D4": "Modern cultural development balances inherited customs with urban lifestyles. Even as daily routines become faster, many symbolic rituals are kept to maintain family and community bonds.",
    "D5": "Cultural art forms often carry community values. Decorative patterns and folk performances are passed between generations, reminding people of shared history and social expectations.",
    "D6": "Unwritten codes of public politeness reduce friction between strangers. People tend to keep a comfortable personal distance and avoid overly direct questions in everyday encounters.",
    "D7": "Community celebrations often take an informal form. Local gatherings may combine simple games, homemade refreshments and storytelling without strict ceremonial requirements.",
    "D8": "Classroom culture encourages learners to question assumptions and provide supporting reasoning for their own opinions. Educators act more as facilitators than authoritative figures.",
    "D9": "Many British schools teach values of respect and tolerance for different backgrounds. Students learn to listen carefully and consider alternative views when working with peers from varied social groups.",
    "D10": "Many folk traditions have slowly adapted to contemporary life. Old customs remain popular in local villages while being simplified to fit modern leisure schedules.",
    "D11": "Communities with multiple ethnic backgrounds learn to recognise and tolerate different religious and cultural practices. Neighbours often show consideration for one another's special days and customs.",
    "D12": "Open-house celebration is a well-known social practice. During important festive periods, households welcome visitors from varied backgrounds to share food and friendly conversation.",
    "D13": "School activities are designed to build understanding between students of different cultural origins. Group tasks help young learners practise respectful communication and cooperation.",
    "D14": "Traditional local games carry social lessons. They teach patience, fair play and the value of collaboration, fitting naturally into multicultural community events.",
    "D15": "Cultural heritage varies between regions. Indigenous harvest celebrations in rural areas maintain unique rituals that reflect the close connection between communities and local land.",
    "D16": "The core principle of unity amid diversity guides daily social behaviour. People are taught to express differing views gently to avoid harming community peace.",
    "D17": "Communal mutual assistance is a long-standing social habit. Residents join together to prepare events, help vulnerable households and support shared village needs.",
    "D18": "School materials introduce students to regional languages and customs. This helps children appreciate the wide range of cultural identities within the nation.",
    "D19": "Traditional performance arts such as local music and dance are frequently used at community ceremonies. They reinforce shared values and strengthen group belonging.",
    "D20": "Island communities preserve distinct festive rituals. These may mix ancient spiritual beliefs with organised faith practices, creating unique local celebration styles.",
}

queries = {
    "Q1": ("SH", "What social norms help communities reduce disagreement and maintain peaceful interactions?"),
    "Q2": ("FT", "What communal customs bring people together and strengthen group bonds during seasonal celebrations?"),
    "Q3": ("Edu", "What values are taught at school to support respectful communication in diverse communities?"),
    "Q4": (None, "What simple daily habits help people get along well with those around them?"),
}

# result list: 5 relevant + 5 irrelevant per query (relevant = theme M + one D from each of the four countries)
result_list = {
    "Q1": [("M1", 1), ("D1", 1), ("D6", 1), ("D11", 1), ("D16", 1),
           ("D2", 0), ("D7", 0), ("D12", 0), ("D17", 0), ("D13", 0)],
    "Q2": [("M2", 1), ("D2", 1), ("D7", 1), ("D12", 1), ("D20", 1),
           ("D1", 0), ("D6", 0), ("D11", 0), ("D16", 0), ("D13", 0)],
    "Q3": [("M3", 1), ("D3", 1), ("D9", 1), ("D13", 1), ("D18", 1),
           ("D1", 0), ("D6", 0), ("D11", 0), ("D16", 0), ("D2", 0)],
    "Q4": [("D4", 0), ("D5", 0), ("D10", 0), ("D14", 0), ("D15", 0),
           ("D19", 0), ("D17", 0), ("D7", 0), ("D12", 0), ("D20", 0)],
}


def tokenize(text):
    return re.findall(r"[a-z0-9]+", text.lower())


N = len(documents)
k1, b = 1.5, 0.75
tok = {d: tokenize(t) for d, t in documents.items()}
doc_len = {d: len(tok[d]) for d in tok}
avgdl = sum(doc_len.values()) / N
df = Counter()
for d, toks in tok.items():
    for t in set(toks):
        df[t] += 1


def idf(t):
    return math.log((N - df[t] + 0.5) / (df[t] + 0.5) + 1.0)


def bm25(qtext, d):
    tf = Counter(tok[d])
    dl = doc_len[d]
    s = 0.0
    for t in set(tokenize(qtext)):
        if t not in tf:
            continue
        f = tf[t]
        num = f * (k1 + 1.0)
        den = f + k1 * (1.0 - b + b * dl / avgdl)
        s += idf(t) * num / den
    return s


# generate document_metadata.csv (add culture/theme columns, for use by boost)
doc_rows = []
for d, body in documents.items():
    culture, theme = doc_meta[d]
    summary = body.split(". ")[0] + "."
    doc_rows.append({
        "documentID": d, "title": doc_title[d], "summary": summary,
        "body": body, "wordCount": len(tokenize(body)),
        "culture": culture, "theme": theme,
    })
import pandas as pd
os.makedirs(SM, exist_ok=True)
doc_df = pd.DataFrame(doc_rows)
doc_df.to_csv(os.path.join(SM, "document_metadata.csv"), index=False, encoding="utf-8-sig")
print(f"已写 document_metadata.csv：{len(doc_df)} 篇文档")

# generate query_metadata.csv
query_rows = []
for qid, (theme, qtext) in queries.items():
    rl = result_list[qid]
    # sort these 10 documents by BM25 descending to get the rank order (baseline)
    scored = [(d, bm25(qtext, d), rel) for d, rel in rl]
    scored.sort(key=lambda x: (-x[1], x[0]))
    resultListOrder = [{"rank": i + 1, "docId": d, "bm25Score": round(s, 4), "standardRelevance": rel}
                       for i, (d, s, rel) in enumerate(scored)]
    rel_ids = [d for d, rel in rl if rel == 1]
    query_rows.append({
        "queryId": qid, "queryText": qtext,
        "standardRelevantDocumentIDs": ",".join(rel_ids),
        "queryType": {"SH": "memory-only", "FT": "unseen-mixed", "Edu": "mixed", None: "neutral"}[theme],
        "bm25Parameters": json.dumps({"k1": 1.5, "b": 0.75}),
        "resultListOrder": json.dumps(resultListOrder, ensure_ascii=False),
    })
query_df = pd.DataFrame(query_rows)
query_df.to_csv(os.path.join(SM, "query_metadata.csv"), index=False, encoding="utf-8-sig")
print(f"已写 query_metadata.csv：{len(query_df)} 条查询")

# ===== write sentence/documents.json + queries.json (for generate_search_judgment_data.py to generate SearchJudgmentData.cs) =====
SENTENCE = os.path.join(BASE, "sentence")
os.makedirs(SENTENCE, exist_ok=True)

# summary: about 2 sentences, ~25-35 words, comparable to the old version's length (shown directly in the result entries)
SUMMARIES = {
    "M1": "Chinese social life values face and indirect expression, while British society relies on privacy and quiet politeness. Malaysia builds harmony through mutual respect across diverse ethnic groups.",
    "M2": "Indonesian festivals blend local beliefs with communal dance, and Chinese families reunite for Lunar New Year. British festivals stay low-key with Bonfire Night and village fairs.",
    "M3": "Malaysian schools stress racial harmony, and Indonesian education balances authority with cultural diversity. Modern education broadly passes on shared social values.",
    "D1": "Local social conventions encourage people to preserve good relationships rather than state disagreement openly. These unspoken rules still shape daily conversation.",
    "D2": "Seasonal family gatherings carry deep symbolic meaning. Family members travel from distant cities to reunite and exchange wishes for well-being.",
    "D3": "Traditional educational thinking centres on consistent effort and respect for educators. Families regard steady, repeated practice as the path to long-term progress.",
    "D4": "Modern cultural development balances inherited customs with urban lifestyles. Many symbolic rituals are kept to maintain family and community bonds.",
    "D5": "Cultural art forms often carry community values. Decorative patterns and folk performances pass shared history and social expectations between generations.",
    "D6": "Unwritten codes of public politeness reduce friction between strangers. People keep a comfortable personal distance and avoid overly direct questions.",
    "D7": "Community celebrations often take an informal form. Local gatherings combine simple games, refreshments and storytelling without strict rules.",
    "D8": "Classroom culture encourages learners to question assumptions and give supporting reasoning. Educators act as facilitators rather than authorities.",
    "D9": "British schools teach values of respect and tolerance for different backgrounds. Students learn to listen carefully and consider alternative views.",
    "D10": "Many folk traditions have adapted to contemporary life. Old customs remain popular in villages while being simplified for modern leisure.",
    "D11": "Communities with multiple ethnic backgrounds learn to recognise and tolerate different religious and cultural practices.",
    "D12": "Open-house celebration is a well-known social practice. During festive periods households welcome visitors of varied backgrounds to share food and conversation.",
    "D13": "School activities build understanding between students of different cultural origins. Group tasks help learners practise respectful communication and cooperation.",
    "D14": "Traditional local games carry social lessons. They teach patience, fair play and the value of collaboration in community events.",
    "D15": "Cultural heritage varies between regions. Indigenous harvest celebrations keep unique rituals that connect communities to their land.",
    "D16": "The principle of unity amid diversity guides daily social behaviour. People are taught to express differing views gently to avoid harming community peace.",
    "D17": "Communal mutual assistance is a long-standing social habit. Residents join together to prepare events and support shared village needs.",
    "D18": "School materials introduce students to regional languages and customs. This helps children appreciate the wide range of cultural identities within the nation.",
    "D19": "Traditional performance arts such as local music and dance are used at community ceremonies. They reinforce shared values and strengthen group belonging.",
    "D20": "Island communities preserve distinct festive rituals. These mix ancient spiritual beliefs with organised faith practices to create unique celebrations.",
}

documents_json = {}
for d, body in documents.items():
    summary = SUMMARIES.get(d, body)
    documents_json[d] = {"title": doc_title[d], "body": body, "summary": summary}
with open(os.path.join(SENTENCE, "documents.json"), "w", encoding="utf-8") as f:
    json.dump(documents_json, f, ensure_ascii=False, indent=2)
print(f"已写 sentence/documents.json：{len(documents_json)} 篇")

queries_json = []
for qid, (theme, qtext) in queries.items():
    rl = result_list[qid]
    scored = [(d, bm25(qtext, d), rel) for d, rel in rl]
    scored.sort(key=lambda x: (-x[1], x[0]))
    bm25Top10 = [{"rank": i + 1, "documentID": d, "bm25Score": round(s, 4)}
                 for i, (d, s, rel) in enumerate(scored)]
    rel_ids = [d for d, rel in rl if rel == 1]
    queries_json.append({
        "queryId": qid, "queryText": qtext,
        "standardRelevantDocumentIDs": rel_ids,
        "bm25Top10": bm25Top10,
    })
with open(os.path.join(SENTENCE, "queries.json"), "w", encoding="utf-8") as f:
    json.dump(queries_json, f, ensure_ascii=False, indent=2)
print(f"已写 sentence/queries.json：{len(queries_json)} 条")

print("\n=== 各查询结果列表（按 BM25 降序 = 基线 rank）===")
for qid, (theme, qtext) in queries.items():
    scored = [(d, bm25(qtext, d), rel) for d, rel in result_list[qid]]
    scored.sort(key=lambda x: (-x[1], x[0]))
    print(f"\n{qid} ({theme or 'Neutral'}): {qtext}")
    for i, (d, s, rel) in enumerate(scored, 1):
        mark = "  <== 相关" if rel else ""
        c = doc_meta[d][0]
        print(f"  {i:2d}. {d:4s} [{c:7s}] bm25={s:.4f}{mark}")
