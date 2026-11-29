using System;
using System.Collections.Generic;
using NeonVoid.Core;
using NUnit.Framework;

namespace NeonVoid.Tests
{
    public sealed class TickReceiverSetTests
    {
        private sealed class Receiver : ISimulationTickReceiver
        {
            public int TickOrder { get; set; }
            public Action<long> Action;
            public void OnSimulationTick(long tickIndex) => Action?.Invoke(tickIndex);
        }

        [Test]
        public void RemovalDoesNotSkipFollowingReceiverAndNewOnesWait()
        {
            var set=new TickReceiverSet();
            var trace=new List<string>();
            var b=new Receiver{TickOrder=20,Action=t=>trace.Add("b"+t)};
            var c=new Receiver{TickOrder=5,Action=t=>trace.Add("c"+t)};
            var a=new Receiver{TickOrder=10};
            a.Action=t=>{trace.Add("a"+t);set.Unregister(a);set.Register(c);};
            set.Register(b);set.Register(a);
            set.Step(1);set.Step(2);
            CollectionAssert.AreEqual(new[]{"a1","b1","c2","b2"},trace);
        }

        [Test]
        public void ReusedReceiverCannotRunTwiceInSameTickAndEqualOrderIsStable()
        {
            var set=new TickReceiverSet();
            var trace=new List<string>();
            var a=new Receiver{TickOrder=10};
            var b=new Receiver{TickOrder=10,Action=t=>trace.Add("b"+t)};
            var c=new Receiver{TickOrder=5};
            a.Action=t=>trace.Add("a"+t);
            c.Action=t=>{trace.Add("c"+t);set.Unregister(c);set.Unregister(a);set.Register(a);};
            set.Register(a);set.Register(b);set.Register(c);
            set.Step(1);set.Step(2);
            CollectionAssert.AreEqual(new[]{"c1","b1","b2","a2"},trace);
        }
    }
}
