namespace Mwm.Persistence
{
    public readonly struct SaveReadResult<T>
    {
        public bool Found { get; }
        public T Value { get; }

        public SaveReadResult(T value)
        {
            Found = true;
            Value = value;
        }
    }
}
