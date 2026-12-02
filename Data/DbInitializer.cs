using LibraryService.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LibraryService.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        
        await context.Database.MigrateAsync();

        var passwordHasher = new PasswordHasher<User>();

        if (!await context.Users.AnyAsync(u => u.Role == UserRole.LIBRARIAN))
        {
            var librarian = new User
            {
                Email = "librarian@library.com",
                Name = "Главный Библиотекарь",
                Role = UserRole.LIBRARIAN,
                IsActive = true
            };
            librarian.PasswordHash = passwordHasher.HashPassword(librarian, "LibrarianPassword123!");
            context.Users.Add(librarian);
        }

        if (!await context.Categories.AnyAsync())
        {
            context.Categories.AddRange(
                new Category { Name = "Фантастика" },
                new Category { Name = "Научная литература" }
            );
        }

        if (!await context.Authors.AnyAsync())
        {
            context.Authors.AddRange(
                new Author { Name = "Дж. Р. Р. Толкин", Bio = "Английский писатель" },
                new Author { Name = "Айзек Азимов", Bio = "Писатель-фантаст" }
            );
        }
	if (!await context.Books.AnyAsync())
	{
    	    var tolkien = await context.Authors.FirstAsync(a => a.Name == "Дж. Р. Р. Толкин");
    	    var asimov = await context.Authors.FirstAsync(a => a.Name == "Айзек Азимов");
   	    var fiction = await context.Categories.FirstAsync(c => c.Name == "Фантастика");

	    var bookA = new Book
    	    {
       		 Title = "The Hobbit",
		 Isbn = "9780547928227",
        	 Description = "Test book with 1 copy",
        	 PublicationYear = 1937,
        	 TotalCopies = 1,
        	 AvailableCopies = 1
    	    };
    	    bookA.BookAuthors.Add(new BookAuthor { Author = tolkien });
    	    bookA.BookCategories.Add(new BookCategory { Category = fiction });

    	    var bookB = new Book
    	    {
        	Title = "Foundation",
        	Isbn = null,
        	Description = "Test book with 2 copies",
        	PublicationYear = 1951,
        	TotalCopies = 2,
        	AvailableCopies = 2
            };
    	    bookB.BookAuthors.Add(new BookAuthor { Author = asimov });
    	    bookB.BookCategories.Add(new BookCategory { Category = fiction });

    	    context.Books.AddRange(bookA, bookB);
	}
        await context.SaveChangesAsync();
    }
}
