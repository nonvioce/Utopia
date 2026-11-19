using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>报纸版面(data/newspaper/sections.json)。</summary>
    public readonly struct NewspaperSectionDto
    {
        public readonly string Key;
        public readonly string Title;

        public NewspaperSectionDto(string key, string title)
        {
            Key = key;
            Title = title;
        }
    }

    /// <summary>报纸配置:版面 + 预报噪声。</summary>
    public readonly struct NewspaperDto
    {
        public readonly NewspaperSectionDto[] Sections;
        public readonly Fp32 ForecastNoise;

        public NewspaperDto(NewspaperSectionDto[] sections, Fp32 forecastNoise)
        {
            Sections = sections;
            ForecastNoise = forecastNoise;
        }
    }
}
