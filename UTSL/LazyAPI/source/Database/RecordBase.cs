using LinqToDB;
using LinqToDB.Data;
using TShockAPI;

namespace LazyAPI.Database;

public abstract class RecordBase<T> where T : RecordBase<T>
{
    // Reuse TShock's resolved provider and path. Never dispose its shared DataConnection.
    protected static string ConnectionString = TShock.DB.ConnectionString
        ?? throw new InvalidOperationException("Initialize TShock before opening a LazyAPI context.");

    public class Context : DataConnection
    {
        public ITable<T> Records { get; }
        protected readonly string? TableName;

        public Context(string? tableName) : base(new DataOptions().UseConnectionString(
            TShock.DB.DataProvider, RecordBase<T>.ConnectionString))
        {
            try
            {
                TableName = tableName;
                Records = this.CreateTable<T>(tableName, tableOptions: TableOptions.CreateIfNotExists);
            }
            catch
            {
                Dispose();
                throw;
            }
        }
    }

    internal static Context GetContext(string? tableName) => new(tableName);
}
