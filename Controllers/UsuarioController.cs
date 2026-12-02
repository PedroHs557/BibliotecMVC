
using System.ComponentModel;
using BibliotecMVC.Data;
using BibliotecMVC.Models;
using BibliotecMVC.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Identity.Client;

namespace BibliotecMVC.Controllers;

[Authorize(Roles = "Administrador")]
public class UsuarioController : Controller
{
    private readonly AppDbContext _context;

    // Permite acessar as informações do ambiente da aplicação, como o caminho da pasta wwwroot.
    private readonly IWebHostEnvironment _environment;
    private readonly IPasswordHasher<Usuario> _passwordHasher;

    public UsuarioController(
        AppDbContext context,
        IWebHostEnvironment environment,
        IPasswordHasher<Usuario> passwordHasher)
    {
        _context = context;
        _environment = environment;
        _passwordHasher = passwordHasher;
    }

    // Carrega os cursos cadastrados no banco de dados.
    // O ViewBag utiliza tipagem dinâmica, permitindo criar e acessar as propriedades sem precisar realizar uma conversão explícita de tipo.
    private async Task CarregarCursos()
    {
        ViewBag.Cursos = await _context.Curso
            .OrderBy(c => c.Nome)
            .ToListAsync();
    }

    [HttpGet]
    public async Task<IActionResult> Cadastrar()
    {
        // carrega os cursos cadastrados
        await CarregarCursos();

        // retorna a view com uma view model vazia
        // por boas práticas, é legal retornar a view model para garantir que o model seja inicializado.
        return View(new CadastrarUsuarioViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Cadastrar(CadastrarUsuarioViewModel model)
    {
        if (model.TipoUsuario != "Aluno" && model.TipoUsuario != "Administrador")
        {
            ModelState.AddModelError("TipoUsuario", "Tipo de usuário inválido.");
        }

        bool emailExiste = await _context.Usuario.AnyAsync(u => u.Email == model.Email);

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
        }

        // valida campos específicos de aluno
        if (model.TipoUsuario == "Aluno")
        {
            // valida se o campo está vazio ou se possui espaço em branco
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula.");
            }
            else
            {
                bool matriculaExiste = await _context.Aluno.AnyAsync(a => a.Matricula == model.Matricula);

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada");
                }
            }

            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Informe a data de nascimento");
            }
            // valida se a data cadastrada é maior que a data atual
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Today))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido.");
            }
        }

        if (model.TipoUsuario == "Administrador")
        {
            if (string.IsNullOrWhiteSpace(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF.");
            }
            else
            {
                bool nifExiste = await _context.Administrador.AnyAsync(a => a.NIF == model.NIF);

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado.");
                }
            }
        }

        if (model.Foto != null)
        {
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido. Formatos permitidos: .jpg, .jpeg, .png, .webp");
            }
        }

        if (!ModelState.IsValid)
        {
            await CarregarCursos();
            return View(model);
        }

        Usuario usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            DataCadastro = DateTime.Now,
            Excluido = false
        };

        usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);

        if (model.Foto != null)
        {
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");

            Directory.CreateDirectory(pasta);

            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            var nomeArquivo = Guid.NewGuid().ToString() + extensao;

            var caminho = Path.Combine(pasta, nomeArquivo);

            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                await model.Foto.CopyToAsync(stream);
            }

            usuario.CaminhoFoto = "imgs/usuarios/" + nomeArquivo;

        }

        _context.Usuario.Add(usuario);

        if (model.TipoUsuario == "Aluno")
        {
            Aluno aluno = new Aluno
            {
                IdAlunoNavigation = usuario,
                Matricula = model.Matricula!,
                Celular = model.Celular,
                DataNascimento = model.DataNascimento!.Value,
                IdCurso = model.IdCurso!.Value,
                EmailVerificado = false
            };

            _context.Aluno.Add(aluno);
        }
        if (model.TipoUsuario == "Administrador")
        {
            Administrador administrador = new Administrador
            {
                IdAdministradorNavigation = usuario,
                NIF = model.NIF!,
                NivelAcesso = 1
            };

            _context.Administrador.Add(administrador);
        }

        await _context.SaveChangesAsync();

        TempData["Sucesso"] = "Usuário cadastrado com sucesso!";

        return RedirectToAction("Index");

    }

    [HttpGet]

    public async Task<IActionResult> Index(string? Busca, int? idCurso, string? tipoUsuario, bool? excluido)
    {
        var consulta = _context.Usuario.Include(u => u.Aluno)
            .ThenInclude(a => a!.IdCursoNavigation)
            .Include(u => u.Administrador)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(Busca))
        {
            consulta = consulta.Where(u => 
            u.Nome.Contains(Busca) ||
             u.Email.Contains(Busca) ||
             u.Aluno != null && u.Aluno.IdCurso == idCurso.Value);
        }

        if (idCurso.HasValue)
        {
            consulta = consulta.Where(u => u.Aluno != null && u.Aluno.IdCurso == idCurso.Value);
        }

        if (tipoUsuario == "Aluno")
        {
            consulta = consulta.Where(u => u.Aluno != null);
        }
        else if (tipoUsuario == "Administrador")
        {
            consulta = consulta.Where(u => u.Administrador != null);
        }

        if (excluido.HasValue)
        {
            consulta = consulta.Where(u => u.Excluido == excluido.Value);
        }

        await CarregarCursos();

        ViewBag.Busca = Busca;
        ViewBag.IdCurso = idCurso;
        ViewBag.TipoUsuario = tipoUsuario;
        ViewBag.Excluido = excluido;

        var usuarios = await consulta.OrderBy(u => u.Nome).ToListAsync();
        return View(usuarios);
    }
}