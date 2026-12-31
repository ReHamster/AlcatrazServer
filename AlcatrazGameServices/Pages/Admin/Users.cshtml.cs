using Alcatraz.Context;
using Alcatraz.Context.Entities;
using Alcatraz.DTO.Models;
using Alcatraz.GameServices.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Alcatraz.GameServices.Pages.Admin
{
	public class UsersModel : PageModel
	{
		public int NumRegisteredUsers { get; set; }
		public int NumPages { get; set; }
		[BindProperty(SupportsGet = true, Name = "p")]
		public int CurPage { get; set; } = 1;
		public UserModel CurrentUser { get; set; }

		[BindProperty(SupportsGet = true, Name = "search")]
		public string SearchTerm { get; set; }
		[BindProperty(SupportsGet = true, Name = "sort")]
		public string Sort { get; set; } = "ID";
		[BindProperty(SupportsGet = true, Name = "desc")]
		public bool Desc { get; set; }

		public object Link(int p, string sort, bool desc, uint? id = null) => new { p, search = SearchTerm, sort, desc, id };

		// table columns and what they are sorted by
		public static readonly Dictionary<string, Expression<Func<User, object>>> Columns = new()
		{
			["Nickname"] = x => x.PlayerNickName.ToLower(),
			["Account Name"] = x => x.Username.ToLower(),
			["ID"] = x => x.Id,
			["Admin"] = x => x.IsAdmin,
			["Created Time"] = x => x.CreatedTime,
			["Updated Time"] = x => x.LastUpdateTime,
			["Last Play Time"] = x => x.LastPlayTime,
		};

		public IEnumerable<UserModel> UsersOnPage { get; set; }

		MainDbContext _dbContext;
		private IUserService _userService;

		public UsersModel(MainDbContext dbContext, IUserService userService)
		{
			_dbContext = dbContext;
			_userService = userService;
		}

		public IActionResult OnGet()
		{
			if (!Columns.ContainsKey(Sort ?? ""))
				Sort = "ID";

			var claims = HttpContext.User.Claims;
			var uidClaim = claims.FirstOrDefault(x => x.Type == "uid");

			uint uid = 0;
			if (uidClaim != null && uint.TryParse(uidClaim.Value, out uid))
				CurrentUser = _userService.GetById(uid);

			if (CurrentUser == null)
				return RedirectToPage(PageConstants.SignInUrl);

			var usersRequest = _dbContext.Users
				.Where(x => string.IsNullOrWhiteSpace(SearchTerm) ? true : EF.Functions.Like(x.PlayerNickName, $"%{SearchTerm}%") || EF.Functions.Like(x.Username, $"%{SearchTerm}%"));

			int pageSize = 10;
			NumRegisteredUsers = _dbContext.Users.Count();
			NumPages = Math.Max((usersRequest.Count() + pageSize - 1) / pageSize, 1);
			CurPage = Math.Clamp(CurPage, 1, NumPages);

			var sorted = Desc ? usersRequest.OrderByDescending(Columns[Sort]) : usersRequest.OrderBy(Columns[Sort]);
			var usersPage = sorted.ThenBy(x => x.Id).Skip((CurPage - 1) * pageSize).Take(pageSize).ToArray();

			UsersOnPage = usersPage.Select(x => new UserModel
			{
				Id = x.Id,
				PlayerNickName = x.PlayerNickName,
				Username = x.Username,
				CreatedTime = x.CreatedTime,
				LastUpdateTime = x.LastUpdateTime,
				LastPlayTime = x.LastPlayTime,
				IsAdmin = x.IsAdmin
			});
			return Page();
		}

		public async Task<IActionResult> OnPostResetPassword(uint id)
		{
			var result = _userService.ResetPassword(id);
			if (result.Success)
				TempData["NewPassword"] = $"{_userService.GetById(id).Username}: {result.Data}";

            return RedirectToPage(Link(CurPage, Sort, Desc));
		}

		public IActionResult OnPostFindInactive()
		{
			TempData["Inactive"] = _userService.GetInactiveUsers().Length;
			return RedirectToPage();
		}

		public IActionResult OnPostDeleteInactive()
		{
			TempData["Deleted"] = _userService.DeleteInactiveUsers();
			return RedirectToPage();
		}

        public async Task<IActionResult> OnPostDelete(uint id)
        {
			_userService.Delete(id);

            return RedirectToPage(Link(CurPage, Sort, Desc));
        }
    }
}
