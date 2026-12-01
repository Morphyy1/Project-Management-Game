using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[UnityEngine.DefaultExecutionOrder(-100)] // гарантия: GenerateGraph() в Start() выполнится раньше DemoController.Start()
public class CityGraph : MonoBehaviour
{
    public List<GraphNode> nodes = new List<GraphNode>();
    public List<GraphEdge> edges = new List<GraphEdge>();
    public List<SourceInfo> sources = new List<SourceInfo>();

    [Header("Статичная карта: координаты точек (x, z)")]
    public Vector2[] nodePositions = DefaultPositions();

    [Header("Связи между точками (индексы в nodePositions)")]
    public Vector2Int[] nodeLinks = DefaultLinks();

    [Header("Параметры игрока")]
    public int playerStartIndex = 7;
    public GraphNode playerStartNode;
    public float baseSpeed = 10f; // единиц в минуту
    public float availableTime = 60f; // доступное время в минутах

    [Header("Коэффициенты")]
    public float transportCoeff = 1.0f;
    public float weatherCoeff = 1.0f;

    void Start()
    {
        GenerateGraph();
    }

    public void GenerateGraph()
    {
        nodes.Clear();
        edges.Clear();
        sources.Clear();

        // Вершины берутся из фиксированного набора координат — никакой случайной генерации.
        Vector2[] positions = nodePositions != null && nodePositions.Length > 0
            ? nodePositions
            : DefaultPositions();

        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 pos = new Vector3(positions[i].x, 0f, positions[i].y);
            GraphNode node = new GraphNode(i, pos, $"Точка {i + 1}");
            nodes.Add(node);
        }

        // Рёбра заданы вручную — заранее продуманная карта со связями разной длины.
        CreateEdges();

        playerStartIndex = Mathf.Clamp(playerStartIndex, 0, nodes.Count - 1);
        playerStartNode = nodes[playerStartIndex];

        GenerateSources();
    }

    void CreateEdges()
    {
        Vector2Int[] links = nodeLinks != null && nodeLinks.Length > 0
            ? nodeLinks
            : DefaultLinks();

        foreach (Vector2Int link in links)
        {
            int a = link.x;
            int b = link.y;

            if (a == b || a < 0 || b < 0 || a >= nodes.Count || b >= nodes.Count) continue;

            GraphNode from = nodes[a];
            GraphNode to = nodes[b];

            if (edges.Any(e => (e.from == from && e.to == to) ||
                               (e.from == to && e.to == from))) continue;

            float distance = Vector3.Distance(from.position, to.position);
            GraphEdge edge = new GraphEdge(from, to, distance, GetRandomTerrain());
            edges.Add(edge);

            from.connections.Add(edge);
            to.connections.Add(edge);
        }
    }

    TerrainType GetRandomTerrain()
    {
        float rand = Random.value;
        if (rand < 0.6f) return TerrainType.Road;
        if (rand < 0.9f) return TerrainType.Forest;
        return TerrainType.Swamp;
    }

    void GenerateSources()
    {
        // Выбираем 5 случайных вершин как источники
        var sourceNodes = nodes.OrderBy(n => Random.value).Take(5).ToList();

        foreach (GraphNode node in sourceNodes)
        {
            node.isSource = true;
            float usefulness = Random.Range(0.5f, 1.0f);
            float reliability = Random.Range(0.6f, 1.0f);
            float visitTime = Random.Range(5f, 15f);

            SourceInfo source = new SourceInfo(node, usefulness, reliability, visitTime);
            sources.Add(source);
        }
    }

    public float GetTerrainMultiplier(TerrainType terrain)
    {
        switch (terrain)
        {
            case TerrainType.Road: return 1.0f;
            case TerrainType.Forest: return 0.7f;
            case TerrainType.Swamp: return 0.5f;
            default: return 1.0f;
        }
    }

    // ------------------------------------------------------------- Карта
    // Фиксированные координаты точек: упорядоченная сетка-карта,
    // расстояния между соседями намеренно разные (короткие и длинные участки).
    static Vector2[] DefaultPositions()
    {
        return new[]
        {
            new Vector2(-38f,  32f), // 0
            new Vector2(-44f,  10f), // 1
            new Vector2( -8f,  36f), // 2
            new Vector2(  6f,  15f), // 3
            new Vector2( 30f,  34f), // 4
            new Vector2( 46f,  12f), // 5
            new Vector2(-16f,  -3f), // 6
            new Vector2( 12f,  -5f), // 7
            new Vector2(-35f, -16f), // 8
            new Vector2( 33f, -12f), // 9
            new Vector2(-38f, -33f), // 10
            new Vector2(-10f, -31f), // 11
            new Vector2(  7f, -41f), // 12
            new Vector2( 31f, -37f), // 13
            new Vector2( 48f, -29f)  // 14
        };
    }

    // Фиксированные связи между точками (пары индексов).
    // Карта связная, без случайных рёбер и пересечений.
    static Vector2Int[] DefaultLinks()
    {
        return new[]
        {
            new Vector2Int( 0,  1), new Vector2Int( 0,  2), new Vector2Int( 0,  6),
            new Vector2Int( 1,  8), new Vector2Int( 2,  3), new Vector2Int( 2,  4),
            new Vector2Int( 3,  6), new Vector2Int( 3,  7), new Vector2Int( 4,  5),
            new Vector2Int( 4,  9), new Vector2Int( 5,  9), new Vector2Int( 6,  7),
            new Vector2Int( 6,  8), new Vector2Int( 6, 11), new Vector2Int( 7,  9),
            new Vector2Int( 8, 10), new Vector2Int( 9, 12), new Vector2Int( 9, 13),
            new Vector2Int(10, 11), new Vector2Int(11, 12), new Vector2Int(12, 13),
            new Vector2Int(13, 14)
        };
    }
}
