using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace MinimalAi;

/// <summary>
/// The small marks the list draws beside each assistant's name. Each is its owner's trademark,
/// drawn here only so the lines can be told apart at a glance; Minimal AI is not made by, or
/// affiliated with, any of them. The shapes are taken from the npm package
/// @lobehub/icons-static-svg, version 1.107.0, MIT licence. They are its one-colour drawings,
/// rewritten as plain lines and curves and otherwise left as they are. Hark's is not in that
/// package and is drawn after the icon on Hark's own site.
/// </summary>
internal static class Marks
{
    public const double Size = 24;      // every mark is drawn on a square of this many units

    // A shape, and the mark's own colour where it has one. Without a colour the list uses the
    // colour of its text.
    private readonly record struct Mark(string Shape, Color? Tint = null);

    // This table is the whole list. Adding a mark is one entry here. An id with no entry has no
    // mark, and the list draws its small ring instead.
    //
    // A shape is written in the plainest form the path reader takes. It starts with F0 for the
    // even-odd fill rule or F1 for the nonzero one, whichever its source file names. After that
    // come only M, L, C and Z, with every point given in full as x,y on the square and no more
    // than three decimals. The source files draw each mark right up to the sides of its square,
    // and so do these.
    private static readonly Dictionary<string, Mark> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        // Claude's spark, from icons/claude.svg. The orange is the one claude.ai gives its own icon.
        ["claude"] = new(
            "F0 M4.709,15.955 L9.429,13.308 L9.509,13.078 L9.429,12.95 L9.2,12.95 L8.41,12.902 L5.712,12.829 " +
            "L3.373,12.732 L1.107,12.61 L0.536,12.489 L0,11.784 L0.055,11.432 L0.535,11.111 L1.221,11.171 " +
            "L2.741,11.274 L5.019,11.432 L6.671,11.529 L9.12,11.784 L9.509,11.784 L9.564,11.627 L9.43,11.529 " +
            "L9.327,11.432 L6.969,9.836 L4.417,8.148 L3.081,7.176 L2.357,6.685 L1.993,6.223 L1.835,5.215 " +
            "L2.491,4.493 L3.372,4.553 L3.597,4.614 L4.49,5.3 L6.398,6.776 L8.889,8.609 L9.254,8.913 L9.399,8.81 " +
            "L9.418,8.737 L9.254,8.463 L7.899,6.017 L6.453,3.527 L5.809,2.495 L5.639,1.876 " +
            "C5.574,1.638 5.539,1.393 5.535,1.147 L6.283,0.134 L6.696,0 L7.692,0.134 L8.112,0.498 L8.732,1.912 " +
            "L9.734,4.141 L11.289,7.171 L11.745,8.069 L11.988,8.901 L12.079,9.156 L12.237,9.156 L12.237,9.01 " +
            "L12.365,7.304 L12.602,5.209 L12.832,2.514 L12.912,1.754 L13.288,0.844 L14.035,0.352 L14.619,0.632 " +
            "L15.099,1.317 L15.032,1.761 L14.746,3.612 L14.187,6.515 L13.823,8.457 L14.035,8.457 L14.278,8.215 " +
            "L15.263,6.909 L16.915,4.845 L17.645,4.025 L18.495,3.121 L19.042,2.69 L20.075,2.69 L20.835,3.819 " +
            "L20.495,4.985 L19.431,6.332 L18.55,7.474 L17.286,9.174 L16.496,10.534 L16.569,10.644 L16.757,10.624 " +
            "L19.613,10.018 L21.156,9.738 L22.997,9.423 L23.83,9.811 L23.921,10.206 L23.593,11.013 L21.624,11.499 " +
            "L19.315,11.961 L15.876,12.774 L15.834,12.804 L15.883,12.865 L17.432,13.011 L18.094,13.047 " +
            "L19.716,13.047 L22.736,13.272 L23.526,13.794 L24,14.432 L23.921,14.917 L22.706,15.537 L21.066,15.148 " +
            "L17.237,14.238 L15.925,13.909 L15.743,13.909 L15.743,14.019 L16.836,15.087 L18.842,16.897 " +
            "L21.351,19.227 L21.478,19.805 L21.156,20.26 L20.816,20.211 L18.611,18.554 L17.76,17.807 L15.834,16.187 " +
            "L15.706,16.187 L15.706,16.357 L16.15,17.006 L18.495,20.527 L18.617,21.607 L18.447,21.96 L17.839,22.173 " +
            "L17.171,22.051 L15.797,20.126 L14.382,17.959 L13.239,16.016 L13.099,16.096 L12.425,23.35 L12.109,23.72 " +
            "L11.38,24 L10.773,23.539 L10.451,22.792 L10.773,21.316 L11.162,19.392 L11.477,17.862 L11.763,15.962 " +
            "L11.933,15.33 L11.921,15.288 L11.781,15.306 L10.347,17.273 L8.167,20.218 L6.441,22.063 L6.027,22.227 " +
            "L5.31,21.857 L5.377,21.195 L5.778,20.606 L8.166,17.57 L9.606,15.688 L10.536,14.602 L10.53,14.444 " +
            "L10.475,14.444 L4.132,18.56 L3.002,18.706 L2.515,18.25 L2.576,17.504 L2.807,17.261 L4.715,15.949 " +
            "L4.709,15.955 Z",
            Color.FromRgb(0xD9, 0x77, 0x57)),

        // The OpenAI knot that ChatGPT carries, from icons/openai.svg.
        ["chatgpt"] = new(
            "F0 M9.205,8.658 L9.205,6.398 C9.205,6.208 9.277,6.065 9.443,5.97 L13.986,3.354 " +
            "C14.605,2.997 15.342,2.831 16.103,2.831 C18.957,2.831 20.765,5.043 20.765,7.397 " +
            "C20.765,7.564 20.765,7.754 20.741,7.944 L16.031,5.185 C15.77,5.019 15.436,5.019 15.175,5.185 " +
            "L9.205,8.658 Z M19.814,17.458 L19.814,12.06 C19.814,11.727 19.671,11.49 19.385,11.323 L13.415,7.85 " +
            "L15.365,6.732 C15.509,6.637 15.697,6.637 15.841,6.732 L20.384,9.349 " +
            "C21.693,10.109 22.573,11.727 22.573,13.297 C22.573,15.105 21.503,16.77 19.813,17.46 Z M7.802,12.703 " +
            "L5.852,11.561 C5.685,11.466 5.613,11.323 5.613,11.133 L5.613,5.899 " +
            "C5.613,3.354 7.563,1.427 10.204,1.427 C11.204,1.427 12.131,1.76 12.916,2.355 L8.23,5.067 " +
            "C7.945,5.233 7.802,5.471 7.802,5.804 L7.802,12.702 Z M12,15.128 L9.205,13.558 L9.205,10.228 L12,8.658 " +
            "L14.795,10.228 L14.795,13.558 L12,15.128 Z M13.796,22.358 C12.796,22.358 11.869,22.026 11.084,21.431 " +
            "L15.77,18.719 C16.055,18.553 16.198,18.315 16.198,17.982 L16.198,11.084 L18.172,12.226 " +
            "C18.339,12.321 18.41,12.464 18.41,12.654 L18.41,17.887 C18.41,20.432 16.436,22.359 13.796,22.359 Z " +
            "M8.159,17.055 L3.615,14.438 C2.307,13.677 1.427,12.06 1.427,10.49 C1.421,8.665 2.521,7.019 4.21,6.327 " +
            "L4.21,11.75 C4.21,12.083 4.353,12.321 4.638,12.488 L10.585,15.937 L8.635,17.055 " +
            "C8.491,17.15 8.303,17.15 8.159,17.055 Z M7.897,20.955 C5.209,20.955 3.235,18.934 3.235,16.436 " +
            "C3.235,16.246 3.259,16.056 3.282,15.866 L7.968,18.576 C8.254,18.743 8.539,18.743 8.824,18.576 " +
            "L14.794,15.128 L14.794,17.388 C14.794,17.578 14.724,17.721 14.557,17.816 L10.014,20.432 " +
            "C9.395,20.789 8.658,20.955 7.897,20.955 Z M13.796,23.785 C16.622,23.785 19.057,21.797 19.623,19.029 " +
            "C22.287,18.339 24,15.84 24,13.296 C24,11.631 23.287,10.014 22.002,8.848 " +
            "C22.121,8.348 22.192,7.849 22.192,7.35 C22.192,3.949 19.433,1.403 16.246,1.403 " +
            "C15.604,1.403 14.986,1.498 14.366,1.713 C13.256,0.62 11.763,0.006 10.205,0 " +
            "C7.379,0 4.943,1.988 4.378,4.757 C1.713,5.447 0,7.945 0,10.49 C0,12.156 0.713,13.773 1.998,14.938 " +
            "C1.879,15.438 1.808,15.938 1.808,16.437 C1.808,19.838 4.567,22.383 7.754,22.383 " +
            "C8.396,22.383 9.014,22.288 9.634,22.074 C10.744,23.167 12.238,23.782 13.796,23.787 Z"),

        // Grok's ring and stroke, from icons/grok.svg.
        ["grok"] = new(
            "F0 M9.27,15.29 L17.248,9.393 C17.639,9.103 18.198,9.216 18.385,9.665 " +
            "C19.365,12.034 18.927,14.88 16.975,16.834 C15.024,18.788 12.308,19.216 9.826,18.24 L7.115,19.497 " +
            "C11.004,22.158 15.726,21.5 18.677,18.544 C21.018,16.2 21.743,13.005 21.065,10.124 L21.071,10.131 " +
            "C20.088,5.899 21.313,4.207 23.821,0.748 C23.881,0.666 23.941,0.584 24,0.5 L20.699,3.805 L20.699,3.795 " +
            "L9.267,15.292 Z M7.623,16.723 C4.831,14.053 5.313,9.922 7.694,7.539 " +
            "C9.455,5.776 12.341,5.056 14.86,6.114 L17.565,4.864 C17.003,4.45 16.388,4.114 15.736,3.864 " +
            "C12.386,2.493 8.541,3.268 5.984,5.83 C3.451,8.366 2.654,12.266 4.022,15.594 " +
            "C5.044,18.081 3.369,19.84 1.682,21.616 C1.083,22.246 0.483,22.875 0,23.541 L7.62,16.726 Z"),

        // Hark's mark. It is not in that package: these are three curves fitted to the icon
        // hark.com gives its own pages.
        ["hark"] = new(
            "F1 M0.014,12 C7.702,10.821 13.747,7.628 18.71,1.394 C25.778,6.648 25.778,17.352 18.71,22.606 " +
            "C13.747,16.372 7.702,13.179 0.014,12 Z"),

        // Perplexity's mark, from icons/perplexity.svg.
        ["perplexity"] = new(
            "F0 M19.785,0 L19.785,7.272 L22.5,7.272 L22.5,17.62 L19.565,17.62 L19.565,24 L12.528,17.806 " +
            "L12.528,23.951 L11.437,23.951 L11.437,17.799 L4.392,24 L4.392,17.535 L1.5,17.535 L1.5,7.188 " +
            "L4.384,7.188 L4.384,0 L11.437,6.494 L11.437,0.19 L12.527,0.19 L12.527,6.68 L19.786,0 Z M12.528,9.044 " +
            "L12.528,16.363 L18.474,21.597 L18.474,14.44 L12.528,9.043 Z M11.429,8.964 L5.483,14.362 L5.483,21.597 " +
            "L11.429,16.363 L11.429,8.965 Z M19.565,16.544 L21.409,16.544 L21.409,8.349 L13.46,8.349 L19.565,13.889 " +
            "L19.565,16.544 Z M10.583,8.264 L2.59,8.264 L2.59,16.459 L4.39,16.459 L4.39,13.883 L10.582,8.263 Z " +
            "M5.475,2.476 L5.475,7.186 L10.59,7.186 L5.475,2.476 Z M18.694,2.476 L13.579,7.186 L18.694,7.186 " +
            "L18.694,2.476 Z"),
    };

    private static readonly Dictionary<string, Geometry?> Shapes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Brush> Tints = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The frozen shape for an assistant id, or null when there is none or it cannot be read.</summary>
    public static Geometry? Of(string id)
    {
        if (string.IsNullOrEmpty(id) || !Table.TryGetValue(id, out var mark)) return null;
        if (Shapes.TryGetValue(id, out var shape)) return shape;
        try
        {
            shape = Geometry.Parse(mark.Shape);
            if (!shape.IsFrozen) shape.Freeze();
        }
        catch (Exception) { shape = null; }     // a shape that cannot be read is tried once, not on every repaint
        Shapes[id] = shape;
        return shape;
    }

    /// <summary>The mark's own colour where it has one. Null means the list's text colour.</summary>
    public static Brush? TintOf(string id)
    {
        if (string.IsNullOrEmpty(id) || !Table.TryGetValue(id, out var mark) || mark.Tint is not { } colour) return null;
        if (Tints.TryGetValue(id, out var brush)) return brush;
        brush = new SolidColorBrush(colour);
        brush.Freeze();
        Tints[id] = brush;
        return brush;
    }
}
