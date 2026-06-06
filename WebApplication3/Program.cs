
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// ==========================================
// 1. DOMAIN MODELS LAYER (/Models)
// ==========================================
namespace LibrarySystem.Models
{
    public class Author
    {
        public int AuthorId { get; set; }

        [Required, StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        public string Bio { get; set; } = string.Empty;

        // Navigation Property: One Author has Many Books
        public ICollection<Book> Books { get; set; } = new List<Book>();
    }

    public class Book
    {
        public int BookId { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = string.Empty;

        // Foreign Key
        public int AuthorId { get; set; }

        // Navigation Properties
        public Author? Author { get; set; }
        public ICollection<Genre> Genres { get; set; } = new List<Genre>();
    }

    public class Genre
    {
        public int GenreId { get; set; }

        [Required, StringLength(50)]
        public string Name { get; set; } = string.Empty;

        // Navigation Property: Many-to-Many
        public ICollection<Book> Books { get; set; } = new List<Book>();
    }
}

// ==========================================
// 2. DATA ACCESS LAYER (/Data)
// ==========================================
namespace LibrarySystem.Data
{
    using LibrarySystem.Models;
    using System.Reflection.Emit;

    public class LibraryDbContext : DbContext
    {
        public LibraryDbContext(DbContextOptions<LibraryDbContext> options) : base(options) { }

        public DbSet<Book> Books => Set<Book>();
        public DbSet<Author> Authors => Set<Author>();
        public DbSet<Genre> Genres => Set<Genre>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // One-to-Many: Author -> Books
            modelBuilder.Entity<Book>()
                .HasOne(b => b.Author)
                .WithMany(a => a.Books)
                .HasForeignKey(b => b.AuthorId)
                .OnDelete(DeleteBehavior.Cascade);

            // Many-to-Many: Book <-> Genre (Auto-generates BookGenre join table)
            modelBuilder.Entity<Book>()
                .HasMany(b => b.Genres)
                .WithMany(g => g.Books)
                .UsingEntity<Dictionary<string, object>>(
                    "BookGenre",
                    j => j.HasOne<Genre>().WithMany().HasForeignKey("GenreId"),
                    j => j.HasOne<Book>().WithMany().HasForeignKey("BookId")
                );
        }
    }
}

// ==========================================
// 3. HIGH PERFORMANCE ADVANCED QUERY SERVICE
// ==========================================
namespace LibrarySystem.Services
{
    using LibrarySystem.Data;
    using LibrarySystem.Models;

    public class LibraryQueryService
    {
        private readonly LibraryDbContext _context;
        public LibraryQueryService(LibraryDbContext context) => _context = context;

        // User Story 4: Eager loading avoids N+1 queries; AsNoTracking optimizes performance for large datasets
        public async Task<List<Book>> GetAllBooksWithDetailsAsync()
        {
            return await _context.Books
                .AsNoTracking()
                .Include(b => b.Author)
                .Include(b => b.Genres)
                .ToListAsync();
        }
    }
}

// ==========================================
// 4. API ROUTING CONTROL LAYER (/Controllers)
// ==========================================
namespace LibrarySystem.Controllers
{
    using LibrarySystem.Data;
    using LibrarySystem.Models;
    using Microsoft.AspNetCore.Mvc;

    [ApiController]
    [Route("api/[controller]")]
    public class BooksController : ControllerBase
    {
        private readonly LibraryDbContext _context;
        public BooksController(LibraryDbContext context) => _context = context;

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _context.Books.AsNoTracking().Include(b => b.Author).ToListAsync());

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] Book book)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // Guard Clause: Validate foreign key integrity prior to DB storage commit
            if (!await _context.Authors.AnyAsync(a => a.AuthorId == book.AuthorId))
                return BadRequest($"Foreign Key Violation: Author ID {book.AuthorId} does not exist.");

            await _context.Books.AddAsync(book);
            await _context.SaveChangesAsync();
            return CreatedAtRoute(new { id = book.BookId }, book);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] Book updatedBook)
        {
            if (id != updatedBook.BookId || !ModelState.IsValid) return BadRequest("Mismatched data parameter frames.");

            var existingBook = await _context.Books.FindAsync(id);
            if (existingBook == null) return NotFound($"Book with ID {id} not found.");

            existingBook.Title = updatedBook.Title;
            existingBook.AuthorId = updatedBook.AuthorId;

            await _context.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var book = await _context.Books.FindAsync(id);
            if (book == null) return NotFound();

            _context.Books.Remove(book);
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }

    [ApiController]
    [Route("api/[controller]")]
    public class GenresController : ControllerBase
    {
        private readonly LibraryDbContext _context;
        public GenresController(LibraryDbContext context) => _context = context;

        [HttpPost("assign")]
        public async Task<IActionResult> AssignGenreToBook(int bookId, int genreId)
        {
            var book = await _context.Books.Include(b => b.Genres).FirstOrDefaultAsync(b => b.BookId == bookId);
            var genre = await _context.Genres.FindAsync(genreId);

            if (book == null || genre == null) return NotFound("Target book or genre entity validation failed.");

            if (!book.Genres.Contains(genre))
            {
                book.Genres.Add(genre);
                await _context.SaveChangesAsync();
            }
            return Ok($"Genre '{genre.Name}' added to Book '{book.Title}'.");
        }
    }
}
