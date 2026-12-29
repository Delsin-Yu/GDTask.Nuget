using System;
using System.Threading;

namespace GodotTask;

/// <summary>
/// A subscriber of a <see cref="TriggerEvent{T}" />.
/// </summary>
/// <typeparam name="T">The type of the value the subscription is notified with.</typeparam>
/// <remarks>
/// The interface doubles as the intrusive linked list node the trigger event threads its subscribers on, which is
/// why <see cref="Prev" /> and <see cref="Next" /> are part of it: only <see cref="TriggerEvent{T}" /> is supposed to
/// call them.
/// </remarks>
public interface ITriggerHandler<T>
{
    /// <summary>
    /// Notifies the handler of the next value.
    /// </summary>
    /// <param name="value">The value that was published.</param>
    void OnNext(T value);

    /// <summary>
    /// Notifies the handler that the source failed.
    /// </summary>
    /// <param name="ex">The error the source failed with.</param>
    void OnError(Exception ex);

    /// <summary>
    /// Notifies the handler that the source completed and will publish no further value.
    /// </summary>
    void OnCompleted();

    /// <summary>
    /// Notifies the handler that the source was canceled.
    /// </summary>
    /// <param name="cancellationToken">The token the source was canceled with.</param>
    void OnCanceled(CancellationToken cancellationToken);

    /// <summary>
    /// Gets or sets the previous handler in the list maintained by <see cref="TriggerEvent{T}" />.
    /// </summary>
    ITriggerHandler<T> Prev { get; set; }

    /// <summary>
    /// Gets or sets the next handler in the list maintained by <see cref="TriggerEvent{T}" />.
    /// </summary>
    ITriggerHandler<T> Next { get; set; }
}

/// <summary>
/// A minimal multicast list of <see cref="ITriggerHandler{T}" /> subscribers, used by the reactive properties to
/// broadcast a new value, a completion or an error to every subscriber without allocating.
/// </summary>
/// <typeparam name="T">The type of the value that is published.</typeparam>
/// <remarks>
/// <para>
/// The type is a struct that holds no allocation of its own: the subscribers form an intrusive circular singly linked
/// list through the <see cref="ITriggerHandler{T}.Prev" /> and <see cref="ITriggerHandler{T}.Next" /> properties, so a
/// subscriber may only be registered with one trigger event at a time.
/// </para>
/// <para>
/// Subscribing or unsubscribing from inside a notification is supported: the change is buffered and applied once the
/// current notification round is over. Publishing while the type is already publishing is not, and throws
/// <see cref="InvalidOperationException" /> instead of corrupting the list.
/// </para>
/// <para>
/// Be careful to use, itself is a struct: copy it only when the copy is meant to be an empty, disconnected list,
/// otherwise the subscribers end up shared by two lists.
/// </para>
/// </remarks>
public struct TriggerEvent<T>
{
    private ITriggerHandler<T> _head; // head.prev is last
    private ITriggerHandler<T> _iteratingHead;
    private ITriggerHandler<T> _iteratingNode;

    private static void LogError(Exception ex)
    {
        // UniTask logs with UnityEngine.Debug.LogException here; GDTask routes the error through the same channel as
        // every other unobserved failure, which falls back to GD.PushError when nobody subscribed to the event.
        GDTaskExceptionHandler.PublishUnobservedTaskException(ex);
    }

    /// <summary>
    /// Publishes a value to every subscriber.
    /// </summary>
    /// <param name="value">The value to publish.</param>
    /// <exception cref="InvalidOperationException">The type is already publishing a value.</exception>
    /// <remarks>
    /// A subscriber that throws is logged and removed from the list, the remaining subscribers are still notified.
    /// </remarks>
    public void SetResult(T value)
    {
        if (_iteratingNode != null) throw new InvalidOperationException("Can not trigger itself in iterating.");

        var h = _head;
        while (h != null)
        {
            _iteratingNode = h;

            try
            {
                h.OnNext(value);
            }
            catch (Exception ex)
            {
                LogError(ex);
                Remove(h);
            }

            // If `h` itself is removed by OnNext, h.Next is null.
            // Therefore, instead of looking at h.Next, the `iteratingNode` reference itself is replaced.
            h = h == _iteratingNode ? h.Next : _iteratingNode;
        }

        _iteratingNode = null;
        if (_iteratingHead != null)
        {
            Add(_iteratingHead);
            _iteratingHead = null;
        }
    }

    /// <summary>
    /// Notifies every subscriber that the source was canceled, then unsubscribes all of them.
    /// </summary>
    /// <param name="cancellationToken">The token the source was canceled with.</param>
    /// <exception cref="InvalidOperationException">The type is already publishing.</exception>
    public void SetCanceled(CancellationToken cancellationToken)
    {
        if (_iteratingNode != null) throw new InvalidOperationException("Can not trigger itself in iterating.");

        var h = _head;
        while (h != null)
        {
            _iteratingNode = h;
            try
            {
                h.OnCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                LogError(ex);
            }

            var next = h == _iteratingNode ? h.Next : _iteratingNode;
            _iteratingNode = null;
            Remove(h);
            h = next;
        }

        _iteratingNode = null;
        if (_iteratingHead != null)
        {
            Add(_iteratingHead);
            _iteratingHead = null;
        }
    }

    /// <summary>
    /// Notifies every subscriber that the source completed, then unsubscribes all of them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The type is already publishing.</exception>
    public void SetCompleted()
    {
        if (_iteratingNode != null) throw new InvalidOperationException("Can not trigger itself in iterating.");

        var h = _head;
        while (h != null)
        {
            _iteratingNode = h;
            try
            {
                h.OnCompleted();
            }
            catch (Exception ex)
            {
                LogError(ex);
            }

            var next = h == _iteratingNode ? h.Next : _iteratingNode;
            _iteratingNode = null;
            Remove(h);
            h = next;
        }

        _iteratingNode = null;
        if (_iteratingHead != null)
        {
            Add(_iteratingHead);
            _iteratingHead = null;
        }
    }

    /// <summary>
    /// Notifies every subscriber that the source failed, then unsubscribes all of them.
    /// </summary>
    /// <param name="exception">The error to publish.</param>
    /// <exception cref="InvalidOperationException">The type is already publishing.</exception>
    public void SetError(Exception exception)
    {
        if (_iteratingNode != null) throw new InvalidOperationException("Can not trigger itself in iterating.");

        var h = _head;
        while (h != null)
        {
            _iteratingNode = h;
            try
            {
                h.OnError(exception);
            }
            catch (Exception ex)
            {
                LogError(ex);
            }

            var next = h == _iteratingNode ? h.Next : _iteratingNode;
            _iteratingNode = null;
            Remove(h);
            h = next;
        }

        _iteratingNode = null;
        if (_iteratingHead != null)
        {
            Add(_iteratingHead);
            _iteratingHead = null;
        }
    }

    /// <summary>
    /// Subscribes <paramref name="handler" />, or defers the subscription when it is called from inside a
    /// notification round.
    /// </summary>
    /// <param name="handler">The handler to subscribe.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler" /> is <see langword="null" />.</exception>
    public void Add(ITriggerHandler<T> handler)
    {
        if (handler == null) throw new ArgumentNullException(nameof(handler));

        // zero node.
        if (_head == null)
        {
            _head = handler;
            return;
        }

        if (_iteratingNode != null)
        {
            if (_iteratingHead == null)
            {
                _iteratingHead = handler;
                return;
            }

            var last = _iteratingHead.Prev;
            if (last == null)
            {
                // single node.
                _iteratingHead.Prev = handler;
                _iteratingHead.Next = handler;
                handler.Prev = _iteratingHead;
            }
            else
            {
                // multi node
                _iteratingHead.Prev = handler;
                last.Next = handler;
                handler.Prev = last;
            }
        }
        else
        {
            var last = _head.Prev;
            if (last == null)
            {
                // single node.
                _head.Prev = handler;
                _head.Next = handler;
                handler.Prev = _head;
            }
            else
            {
                // multi node
                _head.Prev = handler;
                last.Next = handler;
                handler.Prev = last;
            }
        }
    }

    /// <summary>
    /// Unsubscribes <paramref name="handler" />, if it is subscribed at all.
    /// </summary>
    /// <param name="handler">The handler to unsubscribe.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler" /> is <see langword="null" />.</exception>
    public void Remove(ITriggerHandler<T> handler)
    {
        if (handler == null) throw new ArgumentNullException(nameof(handler));

        var prev = handler.Prev;
        var next = handler.Next;

        if (next != null) next.Prev = prev;

        if (handler == _head)
            _head = next;
        // when handler is head, prev indicate last so don't use it.
        else if (prev != null) prev.Next = next;

        if (handler == _iteratingNode) _iteratingNode = next;
        if (handler == _iteratingHead) _iteratingHead = next;

        if (_head != null)
            if (_head.Prev == handler)
            {
                if (prev != _head)
                {
                    _head.Prev = prev;
                }
                else
                {
                    _head.Prev = null;
                }
            }

        if (_iteratingHead != null)
            if (_iteratingHead.Prev == handler)
            {
                if (prev != _iteratingHead.Prev)
                {
                    _iteratingHead.Prev = prev;
                }
                else
                {
                    _iteratingHead.Prev = null;
                }
            }

        handler.Prev = null;
        handler.Next = null;
    }
}
