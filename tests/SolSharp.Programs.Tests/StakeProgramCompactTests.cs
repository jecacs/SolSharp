using FluentAssertions;
using NUnit.Framework;
using SolSharp.Core.Primitives;
using static SolSharp.Programs.Tests.StakeProgramTestHelpers;

namespace SolSharp.Programs.Tests;

// Known-answer payloads and account roles captured from stake-interface 5.1.1 Rust builders.
public static class StakeProgramCompactTests
{
    [TestFixture]
    public sealed class Initialize
    {
        [Test]
        public void MatchesStakeInterface511AccountOrderAndWire()
        {
            // Act
            var instruction = StakeProgramCompact.Initialize(Pk(9), new(Pk(1), Pk(2)), new(-2, 3, Pk(4)));

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("00000000" + string.Concat(Enumerable.Repeat("01", 32)) + string.Concat(Enumerable.Repeat("02", 32)) + "feffffffffffffff0300000000000000" + string.Concat(Enumerable.Repeat("04", 32)));
            Metas(instruction).Should().Equal(
                (Pk(9), false, true));
        }
    }

    [TestFixture]
    public sealed class InitializeChecked
    {
        [Test]
        public void MatchesStakeInterface511AccountOrderAndWire()
        {
            // Act
            var instruction = StakeProgramCompact.InitializeChecked(Pk(1), new(Pk(2), Pk(3)));

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("09000000");
            Metas(instruction).Should().Equal(
                (Pk(1), false, true),
                (Pk(2), false, false),
                (Pk(3), true, false));
        }
    }

    [TestFixture]
    public sealed class DelegateStake
    {
        [Test]
        public void MatchesStakeInterface511AccountOrderAndWire()
        {
            // Act
            var instruction = StakeProgramCompact.DelegateStake(Pk(1), Pk(2), Pk(3));

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("02000000");
            Metas(instruction).Should().Equal(
                (Pk(1), false, true),
                (Pk(3), false, false),
                (Pk(2), true, false));
        }
    }

    [TestFixture]
    public sealed class Merge
    {
        [Test]
        public void MatchesStakeInterface511AccountOrderAndWire()
        {
            // Act
            var instruction = StakeProgramCompact.Merge(Pk(1), Pk(2), Pk(3));

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("07000000");
            Metas(instruction).Should().Equal(
                (Pk(1), false, true),
                (Pk(2), false, true),
                (Pk(3), true, false));
        }
    }

    [TestFixture]
    public sealed class Deactivate
    {
        [Test]
        public void MatchesStakeInterface511AccountOrderAndWire()
        {
            // Act
            var instruction = StakeProgramCompact.Deactivate(Pk(1), Pk(2));

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("05000000");
            Metas(instruction).Should().Equal(
                (Pk(1), false, true),
                (Pk(2), true, false));
        }
    }

    [TestFixture]
    public sealed class Authorize
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MatchesStakeInterface511AccountOrderAndWire(bool custodian)
        {
            // Act
            var instruction = StakeProgramCompact.Authorize(Pk(1), Pk(2), Pk(3), StakeAuthorityType.Withdrawer, custodian ? Pk(5) : null);

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("01000000" + string.Concat(Enumerable.Repeat("03", 32)) + "01000000");
            var expected = new List<(PublicKey, bool, bool)>
            {
                (Pk(1), false, true),
                (Pk(2), true, false)
            };
            if (custodian)
                expected.Add((Pk(5), true, false));
            Metas(instruction).Should().Equal(expected);
        }
    }

    [TestFixture]
    public sealed class AuthorizeChecked
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MatchesStakeInterface511AccountOrderAndWire(bool custodian)
        {
            // Act
            var instruction = StakeProgramCompact.AuthorizeChecked(Pk(1), Pk(2), Pk(3), StakeAuthorityType.Staker, custodian ? Pk(5) : null);

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("0a00000000000000");
            var expected = new List<(PublicKey, bool, bool)>
            {
                (Pk(1), false, true),
                (Pk(2), true, false),
                (Pk(3), true, false)
            };
            if (custodian)
                expected.Add((Pk(5), true, false));
            Metas(instruction).Should().Equal(expected);
        }
    }

    [TestFixture]
    public sealed class AuthorizeWithSeed
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MatchesStakeInterface511AccountOrderAndWire(bool custodian)
        {
            // Act
            var instruction = StakeProgramCompact.AuthorizeWithSeed(Pk(1), Pk(2), "ab", Pk(4), Pk(3), StakeAuthorityType.Staker, custodian ? Pk(5) : null);

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("08000000" + string.Concat(Enumerable.Repeat("03", 32)) + "0000000002000000000000006162" + string.Concat(Enumerable.Repeat("04", 32)));
            var expected = new List<(PublicKey, bool, bool)>
            {
                (Pk(1), false, true),
                (Pk(2), true, false)
            };
            if (custodian)
                expected.Add((Pk(5), true, false));
            Metas(instruction).Should().Equal(expected);
        }
    }

    [TestFixture]
    public sealed class AuthorizeCheckedWithSeed
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MatchesStakeInterface511AccountOrderAndWire(bool custodian)
        {
            // Act
            var instruction = StakeProgramCompact.AuthorizeCheckedWithSeed(Pk(1), Pk(2), "ab", Pk(4), Pk(3), StakeAuthorityType.Withdrawer, custodian ? Pk(5) : null);

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("0b0000000100000002000000000000006162" + string.Concat(Enumerable.Repeat("04", 32)));
            var expected = new List<(PublicKey, bool, bool)>
            {
                (Pk(1), false, true),
                (Pk(2), true, false),
                (Pk(3), true, false)
            };
            if (custodian)
                expected.Add((Pk(5), true, false));
            Metas(instruction).Should().Equal(expected);
        }
    }

    [TestFixture]
    public sealed class Withdraw
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MatchesStakeInterface511AccountOrderAndWire(bool custodian)
        {
            // Act
            var instruction = StakeProgramCompact.Withdraw(Pk(1), Pk(2), Pk(3), 0x0102030405060708, custodian ? Pk(5) : null);

            // Assert
            instruction.ProgramId.Should().Be(StakeProgram.ProgramId);
            Hex(instruction).Should().Be("040000000807060504030201");
            var expected = new List<(PublicKey, bool, bool)>
            {
                (Pk(1), false, true),
                (Pk(3), false, true),
                (Pk(2), true, false)
            };
            if (custodian)
                expected.Add((Pk(5), true, false));
            Metas(instruction).Should().Equal(expected);
        }
    }

    [TestFixture]
    public sealed class CreateAccount
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccount(Pk(1), Pk(2), new(Pk(3), Pk(4)), default, 123);
            var legacy = StakeProgram.CreateAccount(Pk(1), Pk(2), new(Pk(3), Pk(4)), default, 123);

            // Assert
            instructions.Should().HaveCount(2);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true));
        }
    }

    [TestFixture]
    public sealed class CreateAccountChecked
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccountChecked(Pk(1), Pk(2), new(Pk(3), Pk(4)), 123);
            var legacy = StakeProgram.CreateAccountChecked(Pk(1), Pk(2), new(Pk(3), Pk(4)), 123);

            // Assert
            instructions.Should().HaveCount(2);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true),
                (Pk(3), false, false),
                (Pk(4), true, false));
        }
    }

    [TestFixture]
    public sealed class CreateAccountWithSeed
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccountWithSeed(Pk(1), Pk(2), Pk(5), "seed", new(Pk(3), Pk(4)), default, 123);
            var legacy = StakeProgram.CreateAccountWithSeed(Pk(1), Pk(2), Pk(5), "seed", new(Pk(3), Pk(4)), default, 123);

            // Assert
            instructions.Should().HaveCount(2);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true));
        }
    }

    [TestFixture]
    public sealed class CreateAccountWithSeedChecked
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccountWithSeedChecked(Pk(1), Pk(2), Pk(5), "seed", new(Pk(3), Pk(4)), 123);
            var legacy = StakeProgram.CreateAccountWithSeedChecked(Pk(1), Pk(2), Pk(5), "seed", new(Pk(3), Pk(4)), 123);

            // Assert
            instructions.Should().HaveCount(2);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true),
                (Pk(3), false, false),
                (Pk(4), true, false));
        }
    }

    [TestFixture]
    public sealed class CreateAccountAndDelegateStake
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccountAndDelegateStake(Pk(1), Pk(2), Pk(6), new(Pk(3), Pk(4)), default, 123);
            var legacy = StakeProgram.CreateAccountAndDelegateStake(Pk(1), Pk(2), Pk(6), new(Pk(3), Pk(4)), default, 123);

            // Assert
            instructions.Should().HaveCount(3);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true));
            Hex(instructions[2]).Should().Be("02000000");
            Metas(instructions[2]).Should().Equal((Pk(2), false, true), (Pk(6), false, false), (Pk(3), true, false));
        }
    }

    [TestFixture]
    public sealed class CreateAccountWithSeedAndDelegateStake
    {
        [Test]
        public void PreservesSystemInstructionAndCompactsStakeInstructions()
        {
            // Act
            var instructions = StakeProgramCompact.CreateAccountWithSeedAndDelegateStake(Pk(1), Pk(2), Pk(5), "seed", Pk(6), new(Pk(3), Pk(4)), default, 123);
            var legacy = StakeProgram.CreateAccountWithSeedAndDelegateStake(Pk(1), Pk(2), Pk(5), "seed", Pk(6), new(Pk(3), Pk(4)), default, 123);

            // Assert
            instructions.Should().HaveCount(3);
            instructions[0].Should().BeEquivalentTo(legacy[0]);
            instructions[1].Data.Should().Equal(legacy[1].Data);
            Metas(instructions[1]).Should().Equal(
                (Pk(2), false, true));
            Hex(instructions[2]).Should().Be("02000000");
            Metas(instructions[2]).Should().Equal((Pk(2), false, true), (Pk(6), false, false), (Pk(3), true, false));
        }
    }
}
