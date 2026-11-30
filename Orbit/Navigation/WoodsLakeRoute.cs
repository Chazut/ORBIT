using System;
using UnityEngine;

namespace Orbit.Navigation;

// Walkable landmarks around the northern shore of the large Woods lake, sampled
// from the Woods mesh. The southern side of the lake is outside the playable area.
// Points guide the search; the live NavMesh still has to connect every leg.
internal struct WoodsLakeRoute
{
    private static readonly Vector3[] Shore =
    {
        new(-83.40f, -15.91f, 292.34f), new(-107.73f, -12.66f, 215.24f),
        new(-101.33f, -3.60f, 147.67f), new(-36.24f, -14.15f, 122.24f),
        new(15.00f, -15.23f, 88.13f), new(92.25f, -10.84f, 98.09f),
        new(162.76f, -8.63f, 128.53f), new(213.67f, -9.33f, 199.00f),
        new(238.63f, -7.73f, 238.63f), new(273.36f, -10.08f, 294.52f)
    };
    private int _index, _end, _direction;
    internal Vector3? Current => _direction == 0 ? null : Shore[_index];

    internal static WoodsLakeRoute Between(string map, Vector3 from, Vector3 to)
    {
        const float waterX = 55f;
        if (!string.Equals(map, "Woods", StringComparison.OrdinalIgnoreCase)
            || (from.x < waterX) == (to.x < waterX)) return default;
        var z = from.z + (to.z - from.z) * ((waterX - from.x) / (to.x - from.x));
        if (z < 125f || z > 455f) return default;

        int Nearest(Vector3 point)
        {
            var index = -1;
            for (var i = 0; i < Shore.Length; i++)
                if ((Shore[i].x < waterX) == (point.x < waterX)
                    && (index < 0 || (Shore[i] - point).sqrMagnitude < (Shore[index] - point).sqrMagnitude))
                    index = i;
            return index;
        }
        var first = Nearest(from);
        var last = Nearest(to);
        var route = new WoodsLakeRoute { _index = first, _end = last, _direction = first < last ? 1 : -1 };
        route.Advance(from);
        return route;
    }

    internal bool Advance(Vector3 feet)
    {
        if (_direction == 0 || (feet - Shore[_index]).sqrMagnitude > 25f) return false;
        if (_index == _end) _direction = 0;
        else _index += _direction;
        return true;
    }
}
