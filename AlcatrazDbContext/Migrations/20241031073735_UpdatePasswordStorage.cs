using Alcatraz.DTO.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Linq;


#nullable disable

namespace Alcatraz.Context.Migrations
{
    /// <inheritdoc />
    public partial class UpdatePasswordStorage : Migration
    {
        MainDbContext _dbContext;
		public UpdatePasswordStorage(MainDbContext context)
		{
            _dbContext = context;
		}

		/// <inheritdoc />
		protected override void Up(MigrationBuilder migrationBuilder)
        {
			// read only the columns that exist at this point, the current model already has newer ones
			foreach (var user in _dbContext.Users.Select(x => new { x.Id, x.Password }))
            {
				var hash = SecurePasswordHasher.Hash($"{user.Id}-{user.Password}");	// base64
				migrationBuilder.Sql($"UPDATE Users SET Password = '{hash}' WHERE Id = {user.Id}");
			}
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }

}
