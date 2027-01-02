using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic;
using Totem.Common.Localization.Resources;
using Totem.Domain.Aggregates.PasswordAggregate;
using Totem.Domain.Models.PasswordModels;

namespace Totem.Infra.Data.Queries.PasswordQueries
{
	public class PasswordQueries : IPasswordQueries
	{
		private readonly TotemDbContext _context;

		public PasswordQueries(TotemDbContext context)
		{
			_context = context;
		}

		public async Task<List<AttendanceDisplayView>> GetLatestCallsAsync()
		{
			// Ultimas chamadas: pela hora em que a senha foi para o guiche, nao pela hora em que foi gerada.
			var passwords = await _context.Passwords
				.Include(x => x.ServiceLocation)
				.Where(x => x.ServiceLocationId != null)
				.OrderByDescending(x => x.AssignedAt)
				.Take(6)
				.ToListAsync();

			return passwords
				.Select((x, index) => new AttendanceDisplayView
				{
					PasswordCode = x.DisplayCode,
					ServiceLocationName = x.ServiceLocation?.Name ?? Labels.NoServiceLocation,
					ServiceLocationNumber = x.ServiceLocation?.Number,
					Index = index + 1
				})
				.ToList();
		}

		public async Task<List<PasswordView>> GetListPasswordsAsync(Guid queueId)
		{
			var list = await _context.Passwords
				.Include(x => x.ServiceLocation)
				.Where(x => x.QueueId == queueId)
				.OrderByDescending(x => x.Preferential)
				.ThenBy(x => x.CreatedAt)
				.ToListAsync();

			return list.Select(password => (PasswordView)password).ToList();
		}

	}
}
