using System;
using Microsoft.Extensions.DependencyInjection;

public class ViewModelFactory
{
    private readonly IServiceProvider _sp;

    public ViewModelFactory(IServiceProvider sp)
    {
        _sp = sp;
    }

    public T Create<T>() where T : class
        => _sp.GetRequiredService<T>();
}