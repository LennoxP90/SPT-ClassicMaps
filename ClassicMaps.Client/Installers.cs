namespace ClassicMaps.Client
{
    /// <summary>
    /// Every module's install, in order: the choice machinery first, because the map modules read
    /// ClientMaps and RaidChoice. Each half lives in its own file.
    /// </summary>
    internal static partial class Installers
    {
        internal static void Run()
        {
            Choice();
            Factory();
            Labs();
            Lighthouse();
            Interchange();
            Customs();
        }

        static partial void Choice();
        static partial void Factory();
        static partial void Labs();
        static partial void Lighthouse();
        static partial void Interchange();
        static partial void Customs();
    }
}
