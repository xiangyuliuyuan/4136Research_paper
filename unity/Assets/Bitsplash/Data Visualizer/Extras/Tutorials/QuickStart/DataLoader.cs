using DataVisualizer;
using UnityEngine;

public class DataLoader : MonoBehaviour
{
    public DataSeriesChart chart;

    // Start is called before the first frame update
    void Start()
    {
        var category1 = chart.DataSource.GetCategory("dataseries-1");

        for (int i = 0; i < 1000; i++)
        {
            category1.Data.Append(i, Random.Range(0.0f,5.0f));
        }
    }
}