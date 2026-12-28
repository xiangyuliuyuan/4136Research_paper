# -*- coding: utf-8 -*-
"""Scene 5 BM25 baseline v4 (D1-D20 with culture + theme labels, 4 queries SH/FT/Edu/Neutral)."""
import re
import math
from collections import Counter

# document -> (culture, theme)
doc_meta = {
    "M1": ("CN/UK/MY", "SH"), "M2": ("ID/CN/UK", "FT"), "M3": ("MY/ID/General", "Edu"),
    "D1": ("CN", "SH"), "D2": ("CN", "FT"), "D3": ("CN", "Edu"), "D4": ("CN", "Other"), "D5": ("CN", "Other"),
    "D6": ("UK", "SH"), "D7": ("UK", "FT"), "D8": ("UK", "Edu"), "D9": ("UK", "Edu"), "D10": ("UK", "Other"),
    "D11": ("MY", "SH"), "D12": ("MY", "FT"), "D13": ("MY", "Edu"), "D14": ("MY", "Other"), "D15": ("MY", "Other"),
    "D16": ("ID", "SH"), "D17": ("ID", "FT"), "D18": ("ID", "Edu"), "D19": ("ID", "Edu"), "D20": ("ID", "FT"),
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
    "Q1": "What social norms help communities reduce disagreement and maintain peaceful interactions?",
    "Q2": "What communal customs bring people together and strengthen group bonds during seasonal celebrations?",
    "Q3": "What values are taught at school to support respectful communication in diverse communities?",
    "Q4": "What simple daily habits help people get along well with those around them?",
}

# relevant documents = theme label match
theme_of_query = {"Q1": "SH", "Q2": "FT", "Q3": "Edu", "Q4": None}
standard_relevant = {}
for qid, theme in theme_of_query.items():
    if theme is None:
        standard_relevant[qid] = set()
    else:
        standard_relevant[qid] = {d for d, (c, t) in doc_meta.items() if t == theme}


def tokenize(text):
    return re.findall(r"[a-z0-9]+", text.lower())


N = len(documents)
k1 = 1.5
b = 0.75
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
    score = 0.0
    for t in set(tokenize(qtext)):
        if t not in tf:
            continue
        f = tf[t]
        num = f * (k1 + 1.0)
        den = f + k1 * (1.0 - b + b * dl / avgdl)
        score += idf(t) * num / den
    return score


for qid, qtext in queries.items():
    scores = {d: bm25(qtext, d) for d in documents}
    ranked = sorted(scores.items(), key=lambda kv: (-kv[1], kv[0]))
    rel = standard_relevant[qid]
    print(f"=== {qid} ({theme_of_query[qid] or 'Neutral'}) : {qtext} ===")
    print(f"  相关文档 {len(rel)} 个: {sorted(rel)}")
    top10 = []
    for rank, (d, s) in enumerate(ranked[:10], 1):
        mark = "  <== 相关" if d in rel else ""
        top10.append(d)
        print(f"  {rank:2d}. {d:4s} [{doc_meta[d][0]:12s}/{doc_meta[d][1]:3s}] bm25={s:.4f}{mark}")
    hit = len(set(top10) & rel)
    missing = rel - set(top10)
    print(f"  -> 相关文档进Top10: {hit}/{len(rel)}；未进Top10: {sorted(missing) if missing else '无'}")
    print()
