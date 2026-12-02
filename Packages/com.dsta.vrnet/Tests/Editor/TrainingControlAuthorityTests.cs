using System;
using System.Collections.Generic;
using DSTA.VRNet.Training;
using NUnit.Framework;

namespace DSTA.VRNet.Tests
{
    public class TrainingControlAuthorityTests
    {
        const ulong Alice = 10;
        const ulong Bob = 20;
        TrainingControlAuthority _authority;
        List<TrainingOperation> _operations;

        static TrainingControlDefinition[] Catalog() => new[]
        {
            new TrainingControlDefinition("button", "Push button", TrainingControlKind.MomentaryButton),
            new TrainingControlDefinition("toggle", "Power toggle", TrainingControlKind.Toggle),
            new TrainingControlDefinition("dial", "Level dial", TrainingControlKind.Dial, 0.25f)
        };

        [SetUp]
        public void SetUp()
        {
            _authority = new TrainingControlAuthority(Catalog(), 2);
            _authority.Connect(Alice);
            _authority.Connect(Bob);
            _operations = new List<TrainingOperation>();
            _authority.OperationAccepted += _operations.Add;
        }

        bool Apply(ulong actor, string id, TrainingControlCommand command, double time = 0,
            uint token = 1, float value = 0) => _authority.TryApply(actor, id, command, value, token, time);

        TrainingControlState State(string id)
        {
            Assert.IsTrue(_authority.TryGetState(id, out var state), "Known catalog ID must have state");
            return state;
        }

        [Test]
        public void CatalogCreatesInitialValuesInStableOrder()
        {
            var states = _authority.CaptureState();
            Assert.AreEqual(3, states.Length);
            Assert.AreEqual("button", states[0].Id);
            Assert.AreEqual("toggle", states[1].Id);
            Assert.AreEqual("dial", states[2].Id);
            Assert.AreEqual(0.25f, states[2].Value);
            Assert.IsFalse(states[2].Held);
        }

        [Test]
        public void CatalogIsCopiedSoCallerCannotChangeAuthoritativeIdsOrKinds()
        {
            var definitions = Catalog();
            var authority = new TrainingControlAuthority(definitions);
            definitions[0].Id = "replaced";
            definitions[0].Kind = TrainingControlKind.Toggle;
            authority.Connect(Alice);
            Assert.IsTrue(authority.TryApply(Alice, "button", TrainingControlCommand.Begin, 0, 1, 0));
            Assert.IsFalse(authority.TryGetState("replaced", out _));
        }

        [Test]
        public void DuplicateCatalogIdIsRejected()
        {
            var definitions = Catalog();
            definitions[1].Id = "button";
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public void EmptyCatalogIdIsRejected(string id)
        {
            var definitions = Catalog();
            definitions[0].Id = id;
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(-0.01f)]
        [TestCase(1.01f)]
        public void InvalidInitialValueIsRejected(float value)
        {
            var definitions = Catalog();
            definitions[2].InitialValue = value;
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
        }

        [Test]
        public void DiscreteControlsRejectFractionalOrPressedInitialState()
        {
            var definitions = Catalog();
            definitions[0].InitialValue = 1;
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
            definitions[0].InitialValue = 0;
            definitions[1].InitialValue = 0.5f;
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
        }

        [Test]
        public void InvalidKindAndLeaseAreRejected()
        {
            var definitions = Catalog();
            definitions[0].Kind = (TrainingControlKind)99;
            Assert.Throws<ArgumentException>(() => new TrainingControlAuthority(definitions));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrainingControlAuthority(Catalog(), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrainingControlAuthority(Catalog(), double.NaN));
        }

        [Test]
        public void ButtonBeginsOnceAndReleasesOnceDespiteDuplicateRequests()
        {
            Assert.IsTrue(Apply(Alice, "button", TrainingControlCommand.Begin));
            Assert.AreEqual(1, State("button").Value);
            Assert.IsTrue(State("button").Held);
            Assert.IsTrue(Apply(Alice, "button", TrainingControlCommand.Begin, 0.1));
            Assert.AreEqual(1, _operations.Count);
            Assert.IsTrue(Apply(Alice, "button", TrainingControlCommand.End, 0.2));
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.End, 0.3));
            Assert.AreEqual(0, State("button").Value);
            Assert.IsFalse(State("button").Held);
            Assert.AreEqual(2, _operations.Count);
            Assert.AreEqual(TrainingOperationPhase.Begin, _operations[0].Phase);
            Assert.AreEqual(TrainingOperationPhase.End, _operations[1].Phase);
        }

        [Test]
        public void OperationHandlerObservesTheNewStateAndAuthenticatedActor()
        {
            TrainingControlState observed = default;
            _authority.OperationAccepted += operation => observed = State(operation.ControlId);
            Apply(Alice, "button", TrainingControlCommand.Begin);
            Assert.AreEqual(1, observed.Value);
            Assert.AreEqual(Alice, observed.HolderClientId);
            Assert.AreEqual(Alice, _operations[0].ClientId);
            Assert.AreEqual("Push button", _operations[0].Label);
            Assert.IsFalse(_operations[0].IsInstructor);
        }

        [Test]
        public void OtherActorCannotGrabChangeOrReleaseHeldDial()
        {
            Assert.IsTrue(Apply(Alice, "dial", TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Bob, "dial", TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Bob, "dial", TrainingControlCommand.SetValue, value: 0.9f));
            Assert.IsFalse(Apply(Bob, "dial", TrainingControlCommand.End));
            Assert.IsFalse(Apply(Bob, "dial", TrainingControlCommand.Renew));
            Assert.AreEqual(0.25f, State("dial").Value);
            Assert.AreEqual(Alice, State("dial").HolderClientId);
            Assert.AreEqual(1, _operations.Count);
        }

        [Test]
        public void DialUpdatesStateWithoutProducingPerFrameOperations()
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            for (var i = 1; i <= 10; i++)
                Assert.IsTrue(Apply(Alice, "dial", TrainingControlCommand.SetValue, i * 0.05, value: i * 0.1f));
            Assert.AreEqual(1, State("dial").Value);
            Assert.AreEqual(1, _operations.Count);
            Assert.IsTrue(Apply(Alice, "dial", TrainingControlCommand.End, 0.6));
            Assert.AreEqual(1, State("dial").Value);
            Assert.AreEqual(2, _operations.Count);
            Assert.AreEqual(1, _operations[1].Value);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        [TestCase(-0.001f)]
        [TestCase(1.001f)]
        public void InvalidDialValueCannotChangeStateOrRenewLease(float value)
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.SetValue, 1.5, value: value));
            _authority.Tick(2);
            Assert.AreEqual(0.25f, State("dial").Value);
            Assert.IsFalse(State("dial").Held);
        }

        [Test]
        public void UnknownIdUnconnectedSenderZeroTokenAndInvalidCommandAreRejected()
        {
            Assert.IsFalse(Apply(30, "button", TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Alice, "missing", TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Alice, null, TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.Begin, token: 0));
            Assert.IsFalse(Apply(Alice, "button", (TrainingControlCommand)99));
            Assert.AreEqual(0, _operations.Count);
            Assert.IsFalse(State("button").Held);
        }

        [Test]
        public void OnlyDialAcceptsValuesAndOnlyToggleAcceptsActivation()
        {
            Apply(Alice, "button", TrainingControlCommand.Begin);
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.SetValue, value: 0.5f));
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.Activate));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.Activate));
            Assert.IsFalse(Apply(Alice, "toggle", TrainingControlCommand.Begin));
            Assert.IsFalse(Apply(Alice, "toggle", TrainingControlCommand.SetValue, value: 1));
            Assert.AreEqual(1, State("button").Value);
            Assert.AreEqual(0, State("toggle").Value);
        }

        [Test]
        public void ToggleActivationChangesOncePerNewTokenWithActorMetadata()
        {
            Assert.IsTrue(Apply(Alice, "toggle", TrainingControlCommand.Activate));
            Assert.IsFalse(Apply(Alice, "toggle", TrainingControlCommand.Activate, 0.1));
            Assert.AreEqual(1, State("toggle").Value);
            Assert.IsTrue(Apply(Alice, "toggle", TrainingControlCommand.Activate, 0.2, 2));
            Assert.IsFalse(Apply(Alice, "toggle", TrainingControlCommand.Activate, 0.3, 1));
            Assert.AreEqual(0, State("toggle").Value);
            Assert.IsFalse(State("toggle").Held);
            Assert.AreEqual(2, _operations.Count);
            Assert.AreEqual(TrainingOperationPhase.Activate, _operations[1].Phase);
            Assert.AreEqual((uint)2, _operations[1].InteractionId);
        }

        [Test]
        public void RapidActivationFloodIsBoundedWithoutBlockingLaterValidActivation()
        {
            Assert.IsTrue(Apply(Alice, "toggle", TrainingControlCommand.Activate));
            for (uint token = 2; token < 30; token++)
                Assert.IsFalse(Apply(Alice, "toggle", TrainingControlCommand.Activate, 0.001, token));
            Assert.AreEqual(1, _operations.Count);
            Assert.IsTrue(Apply(Alice, "toggle", TrainingControlCommand.Activate, 0.1, 30));
            Assert.AreEqual(0, State("toggle").Value);
        }

        [Test]
        public void ReleaseAllowsAnotherActorToAcquireControl()
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            Apply(Alice, "dial", TrainingControlCommand.End, 0.1);
            Assert.IsTrue(Apply(Bob, "dial", TrainingControlCommand.Begin, 0.2));
            Assert.AreEqual(Bob, State("dial").HolderClientId);
        }

        [Test]
        public void PreviousInteractionCannotEndChangeOrRenewNewGrab()
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            Apply(Alice, "dial", TrainingControlCommand.End, 0.1);
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.Begin, 0.2, 1));
            Assert.IsTrue(Apply(Alice, "dial", TrainingControlCommand.Begin, 0.3, 2));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.End, 0.4, 1));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.SetValue, 0.5, 1, 0.8f));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.Renew, 0.6, 1));
            Assert.IsTrue(State("dial").Held);
            Assert.AreEqual((uint)2, State("dial").InteractionId);
            Assert.AreEqual(0.25f, State("dial").Value);
        }

        [Test]
        public void RenewalKeepsStillHeldControlAliveWithoutExtraOperations()
        {
            Apply(Alice, "button", TrainingControlCommand.Begin);
            Assert.IsTrue(Apply(Alice, "button", TrainingControlCommand.Renew, 1.5));
            _authority.Tick(2.1);
            Assert.IsTrue(State("button").Held);
            Assert.AreEqual(1, _operations.Count);
            _authority.Tick(3.5);
            Assert.IsFalse(State("button").Held);
            Assert.AreEqual(0, State("button").Value);
            Assert.AreEqual(TrainingOperationReason.LeaseExpired, _operations[1].Reason);
        }

        [Test]
        public void ExpiredHolderCannotKeepOwnershipBySendingLateRenewal()
        {
            Apply(Alice, "button", TrainingControlCommand.Begin);
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.Renew, 2));
            Assert.IsFalse(State("button").Held);
            Assert.IsTrue(Apply(Bob, "button", TrainingControlCommand.Begin, 2.1));
            Assert.AreEqual(Bob, State("button").HolderClientId);
        }

        [Test]
        public void DisconnectReleasesAllActorHoldsOnlyOnceAndKeepsDialValue()
        {
            Apply(Alice, "button", TrainingControlCommand.Begin);
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            Apply(Alice, "dial", TrainingControlCommand.SetValue, 0.1, value: 0.8f);
            _authority.Disconnect(Alice, 0.2);
            _authority.Disconnect(Alice, 0.3);
            Assert.IsFalse(State("button").Held);
            Assert.AreEqual(0, State("button").Value);
            Assert.IsFalse(State("dial").Held);
            Assert.AreEqual(0.8f, State("dial").Value);
            Assert.AreEqual(4, _operations.Count);
            Assert.AreEqual(TrainingOperationReason.Disconnected, _operations[2].Reason);
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.Begin, 0.4, 2));
            Assert.IsTrue(Apply(Bob, "button", TrainingControlCommand.Begin, 0.4));
        }

        [Test]
        public void InstructorRequiresExplicitEntryPointAndRespectsExistingOwnership()
        {
            _authority.Connect(TrainingControlAuthority.InstructorClientId);
            Assert.IsFalse(Apply(TrainingControlAuthority.InstructorClientId, "button", TrainingControlCommand.Begin));
            Assert.IsTrue(_authority.TryApplyInstructor("button", TrainingControlCommand.Begin, 0, 1, 0));
            Assert.IsTrue(State("button").HolderIsInstructor);
            Assert.IsTrue(_operations[0].IsInstructor);
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.End));
            Assert.IsTrue(_authority.TryApplyInstructor("button", TrainingControlCommand.End, 0, 1, 0.1));
            Assert.IsTrue(Apply(Alice, "button", TrainingControlCommand.Begin, 0.2));
            Assert.IsFalse(_authority.TryApplyInstructor("button", TrainingControlCommand.Begin, 0, 2, 0.3));
        }

        [Test]
        public void StopReleasesHoldsAndRejectsPreviouslyConnectedClients()
        {
            Apply(Alice, "button", TrainingControlCommand.Begin);
            _authority.Stop(0.1);
            Assert.IsFalse(State("button").Held);
            Assert.AreEqual(TrainingOperationReason.SessionStopped, _operations[1].Reason);
            Assert.IsFalse(Apply(Alice, "button", TrainingControlCommand.Begin, 0.2, 2));
        }

        [Test]
        public void InvalidOrBackwardTimeCannotExtendLeaseOrChangeValue()
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin, 1);
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.SetValue, 0.9, value: 0.8f));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.SetValue, double.NaN, value: 0.8f));
            Assert.IsFalse(Apply(Alice, "dial", TrainingControlCommand.SetValue, double.PositiveInfinity, value: 0.8f));
            Assert.AreEqual(0.25f, State("dial").Value);
            _authority.Tick(3);
            Assert.IsFalse(State("dial").Held);
        }

        [Test]
        public void CapturedStateCannotMutateAuthorityAndNewReaderSeesHeldState()
        {
            Apply(Alice, "dial", TrainingControlCommand.Begin);
            Apply(Alice, "dial", TrainingControlCommand.SetValue, 0.1, value: 0.75f);
            var snapshot = _authority.CaptureState();
            Assert.AreEqual(3, snapshot.Length);
            Assert.AreEqual(0.75f, snapshot[2].Value);
            Assert.IsTrue(snapshot[2].Held);
            Assert.AreEqual(Alice, snapshot[2].HolderClientId);
            snapshot[2].Value = 0;
            snapshot[2].Held = false;
            Assert.AreEqual(0.75f, State("dial").Value);
            Assert.IsTrue(State("dial").Held);
        }
    }
}
