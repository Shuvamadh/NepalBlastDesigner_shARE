using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

internal static class DesignInputClone
{
    public static DesignInput From(DesignInput source) =>
        source.Clone();
}
