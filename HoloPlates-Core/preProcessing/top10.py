import json
from pathlib import Path
import networkx as nx
import pandas as pd

minCentrality = 3


def getCommunity(name, communities):
    for idx, community_nodes in enumerate(communities):
        if name in community_nodes:
            return idx
    return 0


def createCommunities():
    df = pd.read_csv('data/hp_all_edges.csv')
    G = nx.Graph()
    for _, row in df.iterrows():
        G.add_edge(row.source, row.target, weight=row.weight)

    return nx.algorithms.community.louvain_communities(G, weight='weight', seed=42)


def createInnerCommunities(top_nodes, links_out):
    G_inner = nx.Graph()
    G_inner.add_nodes_from(top_nodes)

    for row in links_out:
        G_inner.add_edge(row['source'], row['target'], weight=row.get('weight', 1))

    if len(G_inner) == 0:
        return []

    return nx.algorithms.community.louvain_communities(G_inner, weight='weight', seed=42)


def export_book_json(
    out_dir: str = "book_blocks_json",
    include_weight: bool = True,
    only_book: int | None = None,
    top_n: int = 10,
):

    global_partition = createCommunities()
    print(len(global_partition))
    out_path = Path(out_dir)
    out_path.mkdir(parents=True, exist_ok=True)

    chars = pd.read_csv("data/characters.csv")
    chars = chars.drop_duplicates(subset=["book_chapter", "character"]).copy()
    chars["book"] = chars["book_chapter"] // 100
    chars["chapter"] = chars["book_chapter"] % 100

    if only_book is not None:
        chars = chars[chars["book"] == only_book]

    edges_by_book = {}
    for b in sorted(chars["book"].unique()):
        edges_by_book[b] = pd.read_csv(f"data/hp_book{b}_edges.csv")

    for book, gbook in chars.groupby("book", sort=True):
        _ = gbook  # keeps grouping explicit, even if unused below
        e = edges_by_book[book].copy()

        src_weights = e.groupby("source")["weight"].sum()
        tgt_weights = e.groupby("target")["weight"].sum()
        scores = src_weights.add(tgt_weights, fill_value=0)

        all_chars = scores.index.tolist()
        e2 = e[e["source"].isin(all_chars) & e["target"].isin(all_chars)]

        links = []
        for _, row in e2.iterrows():
            link = {"source": row["source"], "target": row["target"]}
            if include_weight:
                link["weight"] = int(row["weight"])
            links.append(link)

        G = nx.Graph()
        for row in links:
            G.add_edge(row['source'], row['target'], weight=row.get('weight', 1))

        centrality = dict(G.degree(weight="weight"))
        keep_nodes = {n for n, c in centrality.items() if c >= minCentrality}

        links = [lk for lk in links if lk["source"] in keep_nodes and lk["target"] in keep_nodes]
        G_full = G.subgraph(keep_nodes).copy() if keep_nodes else G.copy()

        centrality_full = dict(G_full.degree(weight="weight"))
        top_nodes = sorted(centrality_full.keys(), key=lambda n: (-centrality_full[n], n))[:top_n]
        top_set = set(top_nodes)

        links_out = [lk for lk in links if lk["source"] in top_set and lk["target"] in top_set]
        character_list = sorted(top_nodes, key=lambda n: (-centrality_full[n], n))
        id_map = {name: str(i + 1) for i, name in enumerate(character_list)}

        inner_partition = createInnerCommunities(character_list, links_out)

        nodes = [
            {
                "id": id_map[name],
                "name": name,
                "community": getCommunity(name, global_partition),
                "inner_community": getCommunity(name, inner_partition),
                "degree": int(centrality.get(name, 0)),
            }
            for name in character_list
        ]

        payload = {"nodes": nodes, "links": links_out}
        filename = out_path / f"book{book}.json"

        with open(filename, "w", encoding="utf-8") as f:
            json.dump(payload, f, ensure_ascii=False, indent=0)

    print(f"Done. Wrote book JSON files to: {out_path.resolve()}")


if __name__ == "__main__":
    export_book_json(
        out_dir="book_blocks_json",
        include_weight=True,
        only_book=None,
        top_n=10,
    )
