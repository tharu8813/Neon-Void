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
        public void LargeMixedBatchPreservesPriorityAndRegistrationSequence()
        {
            var set = new TickReceiverSet();
            var trace = new List<int>();
            var old = new Receiver[512];
            var added = new Receiver[512];
            for (int i = 0; i < old.Length; i++)
            {
                int index = i;
                old[i] = new Receiver { TickOrder = i % 8, Action = t => trace.Add(index) };
                added[i] = new Receiver { TickOrder = i % 8, Action = t => trace.Add(512 + index) };
                set.Register(old[i]);
            }

            var driver = new Receiver { TickOrder = -1 };
            driver.Action = t =>
            {
                set.Unregister(driver);
                for (int i = 0; i < old.Length; i++)
                {
                    if (i % 3 == 0)
                    {
                        set.Unregister(old[i]);
                        set.Register(old[i]);
                    }
                    set.Register(added[i]);
                    if (i % 5 == 0) set.Unregister(added[i]);
                }
            };
            set.Register(driver);
            set.Step(1);
            var expected = new List<int>();
            for (int order = 0; order < 8; order++)
                for (int i = order; i < 512; i += 8)
                    if (i % 3 != 0) expected.Add(i);
            CollectionAssert.AreEqual(expected, trace);

            trace.Clear();
            set.Step(2);
            expected.Clear();
            for (int order = 0; order < 8; order++)
            {
                for (int i = order; i < 512; i += 8)
                    if (i % 3 != 0) expected.Add(i);
                for (int i = order; i < 512; i += 8)
                {
                    if (i % 3 == 0) expected.Add(i);
                    if (i % 5 != 0) expected.Add(512 + i);
                }
            }
            CollectionAssert.AreEqual(expected, trace);
            Assert.AreEqual(expected.Count, set.CountOf<Receiver>());
        }

        [Test]
        public void ExceptionStillFlushesChangesAndAllowsNextTick()
        {
            var set = new TickReceiverSet();
            var trace = new List<int>();
            var late = new Receiver { TickOrder = 10, Action = t => trace.Add(2) };
            var existing = new Receiver { TickOrder = 10, Action = t => trace.Add(1) };
            var driver = new Receiver { TickOrder = 0 };
            driver.Action = t =>
            {
                set.Unregister(driver);
                set.Register(late);
                throw new InvalidOperationException("test");
            };
            set.Register(existing);
            set.Register(driver);
            Assert.Throws<InvalidOperationException>(() => set.Step(1));
            Assert.AreEqual(2, set.CountOf<Receiver>());
            set.Step(2);
            CollectionAssert.AreEqual(new[] { 1, 2 }, trace);
        }

        [Test]
        public void DuplicateRegistrationAndCancelledPendingWorkDoNotChangeOrder()
        {
            var set = new TickReceiverSet();
            var trace = new List<int>();
            var pending = new Receiver { TickOrder = 5, Action = t => trace.Add(3) };
            var first = new Receiver { TickOrder = 10 };
            var second = new Receiver { TickOrder = 10, Action = t => trace.Add(2) };
            first.Action = t =>
            {
                trace.Add(1);
                set.Register(second);
                set.Register(pending);
                set.Register(pending);
                set.Unregister(pending);
                if (t == 2) set.Register(pending);
                set.Unregister(first);
                set.Register(first);
            };
            set.Register(first);
            set.Register(first);
            set.Register(second);
            Assert.AreEqual(2, set.CountOf<Receiver>());
            set.Step(1);
            Assert.AreEqual(2, set.CountOf<Receiver>());
            set.Step(2);
            Assert.AreEqual(3, set.CountOf<Receiver>());
            set.Step(3);
            CollectionAssert.AreEqual(new[] {1,2,2,1,3,2,1}, trace);
        }

        [Test]
        public void ManyRegistrationsPreserveStablePriorityOrder()
        {
            var set = new TickReceiverSet();
            var trace = new List<int>();
            for (int i = 0; i < 512; i++)
            {
                int index = i;
                var receiver = new Receiver { TickOrder = i % 8, Action = t => trace.Add(index) };
                set.Register(receiver);
                set.Register(receiver);
            }
            var expected = new List<int>();
            for (int order = 0; order < 8; order++)
                for (int i = order; i < 512; i += 8) expected.Add(i);
            set.Step(1);
            Assert.AreEqual(512, set.CountOf<Receiver>());
            CollectionAssert.AreEqual(expected, trace);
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
