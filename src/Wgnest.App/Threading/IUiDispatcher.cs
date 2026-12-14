namespace Wgnest.App.Threading;

public interface IUiDispatcher
{
    bool Post(Action action);
}
