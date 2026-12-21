namespace Test.Shared
{
    using System.Threading.Tasks;

    using Prima.Workbench.Data;

    internal sealed class PrimaDatabaseStub : IPrimaDatabase
    {
        internal PrimaDatabaseStub(string dataPath)
        {
            DataPath = dataPath;
            DefaultModelPath = System.IO.Path.Combine(DataPath, "Models");
            DefaultDataPath = System.IO.Path.Combine(DataPath, "Data");
        }

        public string DataPath { get; }

        public string DefaultModelPath { get; }

        public string DefaultDataPath { get; }

        public Task SaveAsync()
        {
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
