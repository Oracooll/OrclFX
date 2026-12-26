namespace OrclFileExplorer.Tests
{
    static class ScaleTests
    {
        [Test]
        static void InterfaceScale()
        {
            int scale = TextStyle.Scale, size = TextStyle.Size, weight = TextStyle.Weight;
            try
            {
                TextStyle.ReadEarly(null);
                Assert.Equal(100, TextStyle.Scale, "default");
                Assert.Equal(75, TextStyle.NormalizeScale(70), "lower bound");
                Assert.Equal(200, TextStyle.NormalizeScale(205), "upper bound");
                Assert.Equal(105, TextStyle.NormalizeScale(104), "step");
                TextStyle.ReadEarly(new[] { "uiscale=80", "textsize=3" });
                Assert.Equal(1.2f, TextStyle.Zoom, "compounds with text preference");
                TextStyle.ReadEarly(new[] { "uiscale=invalid" });
                Assert.Equal(100, TextStyle.Scale, "invalid preference");
            }
            finally { TextStyle.Scale = scale; TextStyle.Size = size; TextStyle.Weight = weight; }
        }
    }
}
