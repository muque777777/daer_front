namespace ChangPai.Core
{
    /// <summary>金币/钻石等数值的显示格式。</summary>
    public static class NumberFormat
    {
        public static string Compact(long value)
        {
            if (value >= 100000000) return (value / 100000000f).ToString("0.##") + "亿";
            if (value >= 10000) return (value / 10000f).ToString("0.##") + "万";
            return value.ToString();
        }
    }
}
