using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SprintBoard.Api.Data;
using SprintBoard.Api.Models;

namespace SprintBoard.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/projects")]
public sealed class ProjectsController(
    ApplicationDbContext dbContext,
    UserManager<AppUser> userManager) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("List the current user's projects")]
    [ProducesResponseType(typeof(IReadOnlyList<ProjectResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ProjectResponse>>> GetProjects(CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var projects = await dbContext.Projects
            .AsNoTracking()
            .Where(project => project.OwnerId == ownerId)
            .OrderBy(project => project.Name)
            .Select(project => new ProjectResponse(
                project.Id, project.Name, project.Description, project.CreatedAt, project.UpdatedAt))
            .ToListAsync(cancellationToken);

        return Ok(projects);
    }

    [HttpGet("{id:guid}")]
    [EndpointSummary("Get an owned project")]
    [ProducesResponseType(typeof(ProjectResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectResponse>> GetProject(Guid id, CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var project = await dbContext.Projects
            .AsNoTracking()
            .Where(item => item.Id == id && item.OwnerId == ownerId)
            .Select(item => new ProjectResponse(
                item.Id, item.Name, item.Description, item.CreatedAt, item.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return project is null
            ? Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Project not found",
                detail: "The project was not found or is not accessible.")
            : Ok(project);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Create a project")]
    [EndpointDescription("Project names must be unique within the current user's workspace. Send an antiforgery token.")]
    [ProducesResponseType(typeof(ProjectResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectResponse>> CreateProject(
        CreateProjectRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var name = request.Name.Trim();
        if (await dbContext.Projects.AnyAsync(
            project => project.OwnerId == ownerId && project.Name == name,
            cancellationToken))
        {
            return DuplicateProjectNameProblem();
        }

        var now = DateTimeOffset.UtcNow;
        var project = new WorkspaceProject
        {
            Name = name,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            OwnerId = ownerId,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Projects.Add(project);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            return DuplicateProjectNameProblem();
        }

        var response = ToResponse(project);
        return CreatedAtAction(nameof(GetProject), new { id = project.Id }, response);
    }

    [HttpPut("{id:guid}")]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Update an owned project")]
    [ProducesResponseType(typeof(ProjectResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectResponse>> UpdateProject(
        Guid id,
        UpdateProjectRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var project = await dbContext.Projects
            .SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == ownerId, cancellationToken);

        if (project is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Project not found",
                detail: "The project was not found or is not accessible.");
        }

        var name = request.Name.Trim();
        if (await dbContext.Projects.AnyAsync(
            item => item.OwnerId == ownerId && item.Id != id && item.Name == name,
            cancellationToken))
        {
            return DuplicateProjectNameProblem();
        }

        project.Name = name;
        project.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        var now = DateTimeOffset.UtcNow;
        project.UpdatedAt = now > project.UpdatedAt ? now : project.UpdatedAt.AddTicks(1);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            return DuplicateProjectNameProblem();
        }

        return Ok(ToResponse(project));
    }

    [HttpDelete("{id:guid}")]
    [ValidateAntiForgeryToken]
    [EndpointSummary("Delete an owned project")]
    [EndpointDescription("Deleting a project also deletes its tasks.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProject(Guid id, CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        var project = await dbContext.Projects
            .SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == ownerId, cancellationToken);

        if (project is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Project not found",
                detail: "The project was not found or is not accessible.");
        }

        dbContext.Projects.Remove(project);
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private Guid GetOwnerId() => Guid.Parse(userManager.GetUserId(User)!);

    private ObjectResult DuplicateProjectNameProblem() => Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Project name already exists",
        detail: "A project with this name already exists in your account.");

    private static ProjectResponse ToResponse(WorkspaceProject project) =>
        new(project.Id, project.Name, project.Description, project.CreatedAt, project.UpdatedAt);
}

public sealed record CreateProjectRequest(
    [Required, RegularExpression(@".*\S.*"), StringLength(120, MinimumLength = 1)] string Name,
    [StringLength(2_000)] string? Description);

public sealed record UpdateProjectRequest(
    [Required, RegularExpression(@".*\S.*"), StringLength(120, MinimumLength = 1)] string Name,
    [StringLength(2_000)] string? Description);

public sealed record ProjectResponse(
    Guid Id,
    string Name,
    string? Description,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
