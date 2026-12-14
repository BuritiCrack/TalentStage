using LogisticoWebAPI.Backend.Data;
using LogisticoWebAPI.Backend.Helpers;
using LogisticoWebAPI.Backend.Repositories.Interfaces;
using LogisticoWebAPI.Shared.DTOs;
using LogisticoWebAPI.Shared.Entities;
using LogisticoWebAPI.Shared.Enums;
using LogisticoWebAPI.Shared.Responses;
using Microsoft.EntityFrameworkCore;

namespace LogisticoWebAPI.Backend.Repositories.Implementations
{
    public class WorkGroupsRepository : GenericRepository<WorkGroup>, IWorkGroupsRepository
    {
        private readonly DataContext _context;

        public WorkGroupsRepository(DataContext context) : base(context)
        {
            _context = context;
        }

        public override async Task<ActionResponse<WorkGroup>> GetAsync(int id)
        {
            var workgroup = await _context.WorkGroups
                .Include(wg => wg.Event)
                .Include(wg => wg.Coordinator)
                .Include(wg => wg.Members!)
                    .ThenInclude(m => m.User)
                    .FirstOrDefaultAsync(wg => wg.Id == id);

            if (workgroup == null)
            {
                return new ActionResponse<WorkGroup>
                {
                    WasSuccess = false,
                    Message = "Grupo de trabajo no encontrado"
                };
            }

            return new ActionResponse<WorkGroup>
            {
                WasSuccess = true,
                Result = workgroup
            };
        }

        public async Task<ActionResponse<WorkGroup>> AddAsync(WorkGroupDTO workGroupDTO)
        {
            try
            {
                if (workGroupDTO.ValidateCreationCapacity() is { } capacityError)
                    return new() { Message = capacityError.ErrorMessage };
                if (await _context.WorkGroups.AnyAsync(g => g.EventId == workGroupDTO.EventId && g.CoordinatorId == workGroupDTO.CoordinatorId)
                    || await _context.WorkGroupMembers.AnyAsync(m => m.WorkGroup!.EventId == workGroupDTO.EventId && m.UserId == workGroupDTO.CoordinatorId))
                    return new() { Message = "La persona ya tiene una asignación en este evento." };
                var workGroup = new WorkGroup
                {
                    Name = workGroupDTO.Name,
                    Capacity = workGroupDTO.Capacity,
                    Description = workGroupDTO.Description,
                    CoordinatorId = workGroupDTO.CoordinatorId,
                    EventId = workGroupDTO.EventId,
                };

                _context.WorkGroups.Add(workGroup);
                await _context.SaveChangesAsync();

                return new ActionResponse<WorkGroup>
                {
                    WasSuccess = true,
                    Result = workGroup
                };
            }
            catch (DbUpdateException)
            {
                return new ActionResponse<WorkGroup>
                {
                    WasSuccess = false,
                    Message = "Ya existe un grupo de trabajo con el mismo nombre para este evento."
                };
            }
            catch (Exception ex)
            {
                return new ActionResponse<WorkGroup>
                {
                    WasSuccess = false,
                    Message = ex.Message
                };
            }
        }

        public async Task<bool> IsAdministratorAsync(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            var normalized = email.ToUpperInvariant();
            return await _context.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == normalized
                && (u.UserType == UserType.Admin || u.UserType == UserType.SuperAdmin));
        }

        public async Task<ActionResponse<WorkGroupAdministrationDTO>> GetAdministrationAsync(int id)
        {
            var group = await _context.WorkGroups.AsNoTracking().Where(g => g.Id == id)
                .Select(g => new WorkGroupAdministrationDTO
                { Id = g.Id, EventId = g.EventId, Name = g.Name, CoordinatorId = g.CoordinatorId,
                    Capacity = g.Capacity, MembersCount = g.Members!.Count }).SingleOrDefaultAsync();
            if (group is null) return new() { Message = "Grupo de trabajo no encontrado" };
            group.Coordinators = await _context.Users
                .Where(u => u.Id == group.CoordinatorId || (u.UserType == UserType.Coordinator
                    && _context.EventUsers.Any(a => a.EventId == group.EventId && a.UserId == u.Id && a.Status == ApplicationStatus.Accepted)
                    && !_context.WorkGroups.Any(g => g.EventId == group.EventId && g.CoordinatorId == u.Id && g.Id != id)
                    && !_context.WorkGroupMembers.Any(m => m.WorkGroup!.EventId == group.EventId && m.UserId == u.Id)))
                .OrderBy(u => u.FirstName).ThenBy(u => u.LastName).ThenBy(u => u.Id)
                .Select(u => new WorkGroupPersonDTO { UserId = u.Id, FullName = u.FirstName + " " + u.LastName })
                .ToListAsync();
            return new() { WasSuccess = true, Result = group };
        }

        public Task<ActionResponse<WorkGroup>> AdministerAsync(int id, WorkGroupAdministrationDTO request)
            => WorkGroupCapacityLock.ExecuteAsync(_context, id, () => AdministerLockedAsync(id, request), result => result.WasSuccess);

        private async Task<ActionResponse<WorkGroup>> AdministerLockedAsync(int id, WorkGroupAdministrationDTO request)
        {
            var group = await _context.WorkGroups.SingleOrDefaultAsync(g => g.Id == id);
            if (group is null) return new() { Message = "Grupo de trabajo no encontrado" };
            if (string.IsNullOrWhiteSpace(request.CoordinatorId) || (request.CoordinatorId != group.CoordinatorId
                && !await _context.EventUsers.AnyAsync(a => a.EventId == group.EventId && a.UserId == request.CoordinatorId
                    && a.Status == ApplicationStatus.Accepted && a.User!.UserType == UserType.Coordinator)))
                return new() { Message = "Seleccione un coordinador aceptado en este evento." };
            // Keep legacy assignments unchanged; only new assignments are checked for exclusivity.
            if (request.CoordinatorId != group.CoordinatorId && await _context.WorkGroups.AnyAsync(g =>
                g.Id != id && g.EventId == group.EventId && g.CoordinatorId == request.CoordinatorId))
                return new() { Message = "El coordinador ya dirige otro grupo en este evento." };
            if (request.CoordinatorId != group.CoordinatorId && await _context.WorkGroupMembers.AnyAsync(m =>
                m.WorkGroup!.EventId == group.EventId && m.UserId == request.CoordinatorId))
                return new() { Message = "La persona ya tiene una asignación en este evento." };
            return await SaveGroupAsync(group, request.Name, group.Description, request.CoordinatorId, request.Capacity);
        }

        public Task<ActionResponse<WorkGroup>> UpdateAsync(WorkGroupDTO workGroupDTO)
            => WorkGroupCapacityLock.ExecuteAsync(_context, workGroupDTO.Id, () => UpdateLockedAsync(workGroupDTO), result => result.WasSuccess);

        private async Task<ActionResponse<WorkGroup>> UpdateLockedAsync(WorkGroupDTO workGroupDTO)
        {
            var group = await _context.WorkGroups.SingleOrDefaultAsync(g => g.Id == workGroupDTO.Id);
            if (group is null) return new() { Message = "Grupo de trabajo no encontrado" };
            // Legacy full PUT still ignores event/coordinator replacement. Null preserves capacity.
            return await SaveGroupAsync(group, workGroupDTO.Name, workGroupDTO.Description, group.CoordinatorId, workGroupDTO.Capacity);
        }

        private async Task<ActionResponse<WorkGroup>> SaveGroupAsync(WorkGroup group, string name, string? description, string coordinatorId, int? capacity)
        {
            // Null/omission means unchanged on both edit contracts, never unlimited again.
            var nextCapacity = capacity ?? group.Capacity;
            if (capacity is <= 0) return new() { Message = "El cupo debe ser un número entero mayor que cero." };
            if (capacity.HasValue && capacity.Value < await _context.WorkGroupMembers.CountAsync(m => m.WorkGroupId == group.Id))
                return new() { Message = "El cupo no puede ser inferior al número de integrantes actuales." };
            var validation = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            var model = new WorkGroupDTO { Id = group.Id, Name = name, Description = description, EventId = group.EventId, CoordinatorId = coordinatorId };
            if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(model,
                new System.ComponentModel.DataAnnotations.ValidationContext(model), validation, true))
                return new() { Message = validation[0].ErrorMessage };
            const string duplicate = "Ya existe un grupo de trabajo con el mismo nombre para este evento.";
            if (await _context.WorkGroups.AnyAsync(g => g.Id != group.Id && g.EventId == group.EventId && g.Name == name))
                return new() { Message = duplicate };

            var oldName = group.Name;
            var oldDescription = group.Description;
            var oldCoordinator = group.CoordinatorId;
            var oldCapacity = group.Capacity;
            try
            {
                group.Name = name;
                group.Description = description;
                group.CoordinatorId = coordinatorId;
                group.Capacity = nextCapacity;
                await _context.SaveChangesAsync();
                return new() { WasSuccess = true, Result = group };
            }
            catch (Exception error)
            {
                group.Name = oldName;
                group.Description = oldDescription;
                group.CoordinatorId = oldCoordinator;
                group.Capacity = oldCapacity;
                _context.Entry(group).State = EntityState.Unchanged;
                return new() { Message = error is DbUpdateException ? duplicate : error.Message };
            }
        }

        public override async Task<ActionResponse<IEnumerable<WorkGroup>>> GetAsync(PaginationDTO pagination)
        {
            var queryable = _context.WorkGroups
                .Include(wg => wg.Event)
                .Include(wg => wg.Coordinator)
                .Include(wg => wg.Members)
                .Where(wg => wg.EventId == pagination.Id)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(pagination.Filter))
            {
                queryable = queryable.Where(x => x.Name.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 x.Coordinator!.FirstName.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 x.Coordinator!.LastName.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 (x.Coordinator!.FirstName + " " + x.Coordinator.LastName).ToLower().Contains(pagination.Filter.ToLower()));
            }

            return new ActionResponse<IEnumerable<WorkGroup>>
            {
                WasSuccess = true,
                Result = await queryable
                    .OrderBy(x => x.Name)
                    .Paginate(pagination)
                    .ToListAsync()
            };
        }

        public override async Task<ActionResponse<int>> GetTotalPagesAsync(PaginationDTO pagination)
        {
            var queryable = _context.WorkGroups
                .Include(wg => wg.Coordinator)
                .Where(wg => wg.EventId == pagination.Id)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(pagination.Filter))
            {
                queryable = queryable.Where(x => x.Name.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 x.Coordinator!.FirstName.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 x.Coordinator!.LastName.ToLower().Contains(pagination.Filter.ToLower()) ||
                                                 (x.Coordinator!.FirstName + " " + x.Coordinator.LastName).ToLower().Contains(pagination.Filter.ToLower()));
            }

            double count = await queryable.CountAsync();
            int totalPages = (int)Math.Ceiling(count / pagination.RecordsNumber);

            return new ActionResponse<int>
            {
                WasSuccess = true,
                Result = totalPages
            };
        }

        public async Task<ActionResponse<IEnumerable<User>>> GetEventCoordinatorsAsync(int eventId)
        {
            try
            {
                var coordinators = await _context.EventUsers
                    .Include(eu => eu.User)
                    .Where(eu => eu.EventId == eventId
                        && eu.Status == ApplicationStatus.Accepted
                        && eu.User!.UserType == UserType.Coordinator
                        && !_context.WorkGroups.Any(g => g.EventId == eventId && g.CoordinatorId == eu.UserId)
                        && !_context.WorkGroupMembers.Any(m => m.WorkGroup!.EventId == eventId && m.UserId == eu.UserId))
                    .Select(eu => eu.User!)
                    .OrderBy(u => u.FirstName)
                    .ThenBy(u => u.LastName)
                    .ToListAsync();

                return new ActionResponse<IEnumerable<User>>
                {
                    WasSuccess = true,
                    Result = coordinators
                };
            }
            catch (Exception ex)
            {
                return new ActionResponse<IEnumerable<User>>
                {
                    WasSuccess = false,
                    Message = ex.Message
                };
            }
        }
    }
}