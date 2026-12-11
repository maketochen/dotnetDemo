object gate = new();

async Task Foo()
{
    lock (gate)
    {
        await Task.Delay(1);   // 故意：lock 块里 await
    }
}

await Foo();
