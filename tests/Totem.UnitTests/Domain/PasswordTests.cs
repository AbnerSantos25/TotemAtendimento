using Totem.Common.Domain.Exceptions;
using Totem.Domain.Aggregates.PasswordAggregate;

namespace Totem.UnitTests.Domain
{
	public class PasswordTests
	{
		[Fact(DisplayName = "Senha já atendida não pode ser transferida de fila e os dados não podem ser alterados")]
		public void AssignToQueue_WhenPasswordIsServed_ShouldThrowAndPreserveQueue()
		{
			//Arrange
			var password = new Password(Guid.NewGuid(), preferential: true);
			var oldQueueId = password.QueueId;
			password.AssignToServiceLocation(Guid.NewGuid());
			password.MarkAsServed();

			//Act + Assert
			Assert.Throws<DomainException>(() => password.AssignToQueue(Guid.NewGuid()));
			Assert.Equal(oldQueueId, password.QueueId);
		}

		[Theory(DisplayName = "Código do painel: P ou N e 3 dígitos, igual no GET e no tempo real")]
		[InlineData(12, false, "N012")]
		[InlineData(7, true, "P007")]
		[InlineData(1234, false, "N1234")]
		public void FormatCode_ShouldPrefixTypeAndPadToThreeDigits(int code, bool preferential, string expected)
		{
			Assert.Equal(expected, Password.FormatCode(code, preferential));
		}
	}
}
