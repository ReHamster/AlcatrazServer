using Alcatraz.Context;
using Alcatraz.GameServices.Helpers;
using Alcatraz.GameServices.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QNetZ;

namespace Alcatraz.GameServices
{
	public class Startup
	{
		public Startup(IConfiguration configuration)
		{
			Configuration = configuration;
		}

		public IConfiguration Configuration { get; }

		// This method gets called by the runtime. Use this method to add services to the container.
		public void ConfigureServices(IServiceCollection services)
		{
			// configure strongly typed settings object
			services.Configure<AppSettings>(Configuration.GetSection("AppSettings"));
			services.Configure<QConfiguration>(Configuration.GetSection("Services"));

			services.AddCors();
			services.AddControllers();
			services.AddSession();
			services.AddHttpContextAccessor();

			services.AddRazorPages(options =>
			{
				options.Conventions.AuthorizePage("/Account/Manage");
				options.Conventions.AuthorizeFolder("/Admin", "admin");
				options.Conventions.AllowAnonymousToPage("/Account/SignUp");
				options.Conventions.AllowAnonymousToPage("/Account/SignIn");
				options.Conventions.AllowAnonymousToPage("/Statistics");
				options.Conventions.AllowAnonymousToPage("/PortUsage");
			});

			services.AddAuthorization(options => options.AddPolicy("admin", policy => policy.RequireRole("admin")));
			services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
				.AddCookie(options =>
				{
					options.LoginPath = "/Account/SignIn";
					options.AccessDeniedPath = "/";
					options.ExpireTimeSpan = new System.TimeSpan(0, 15, 0);
					options.SlidingExpiration = true;

					options.Cookie = new CookieBuilder
					{
						SameSite = SameSiteMode.Strict,
						SecurePolicy = CookieSecurePolicy.Always,
						IsEssential = true,
						HttpOnly = true
					};
					options.Cookie.Name = "AuthToken";
				});
#if false
            services.AddSwaggerGen();
#endif
			// register user service
			services.AddScoped<IUserService, UserService>();

			// add servers
			services.AddSingleton<IHostedService, BackendServicesServer>();
			services.AddSingleton<IHostedService, RendezVousServer>();

            var secOpts = Configuration.GetSection("Services").Get<QConfiguration>();
            services.AddDbContext<MainDbContext>(opt =>
			{
				MainDbContext.OnContextBuilding(opt, (DBType)secOpts.DbType, secOpts.DbConnectionString);
			});
		}

		// This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
		public void Configure(IApplicationBuilder app, IWebHostEnvironment env, MainDbContext dbContext)
		{
			// update database if haven't
			dbContext.Database.Migrate();

			// if db context was used during migrations, send changes after all migrations done
			dbContext.SaveChanges();

			// global cors policy
			app.UseCors(x => x
				.AllowAnyOrigin()
				.AllowAnyMethod()
				.AllowAnyHeader());

			if (env.IsDevelopment())
			{
				app.UseDeveloperExceptionPage();
			}

#if false
			// Enable middleware to serve generated Swagger as a JSON endpoint.
			app.UseSwagger();

			// Enable middleware to serve swagger-ui (HTML, JS, CSS, etc.),
			// specifying the Swagger JSON endpoint.
			app.UseSwaggerUI(c =>
			{
				c.SwaggerEndpoint("/swagger/v1/swagger.json", "My API V1");
			});
#endif

			app.UseRouting();

			app.UseAuthentication();
			app.UseAuthorization();
			app.UseSession();

			// custom jwt auth middleware
			app.UseMiddleware<JwtMiddleware>();

			app.UseEndpoints(endpoints =>
			{
				endpoints.MapControllers();
				endpoints.MapRazorPages();
			});
		}
	}
}
