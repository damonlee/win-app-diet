namespace WinAppDiet.Core.Msi;

public interface IMsiCatalog
{
    bool IsRegistered(string productCode);
}
