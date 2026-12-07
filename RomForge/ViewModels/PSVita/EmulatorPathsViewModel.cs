﻿using Common.Localization;
using Common.Models;
using System.IO;
using System.Windows;
using System.Windows.Input;
using RomForge.Core;
using RomForge.Core.Models.PSVita;
using RomForge.Core.Services.PSVita;
using RomForge.Core.UI.Command;
using RomForge.Core.ViewModels;

namespace RomForge.ViewModels.PSVita;

public sealed class EmulatorPathsViewModel : ViewModelBase
{
    public static EmulatorPathsViewModel Instance { get; } = new();

    private static OutputFoldersConfig Config => AppConfig.Instance.OutputFolders;

    public static string? RootPath
    {
        get => Config.VitaPatchEmuRootPath;
        set => Config.VitaPatchEmuRootPath = value;
    }

    public static string? Ux0Path
    {
        get => Config.VitaPatchEmuUx0Path;
        set => Config.VitaPatchEmuUx0Path = value;
    }

    public static string? TexturesPath
    {
        get => Config.VitaPatchEmuTexturesPath;
        set => Config.VitaPatchEmuTexturesPath = value;
    }

    public static Visibility RootHintVisibility => HintVisibility(RootPath);

    public static Visibility Ux0HintVisibility => HintVisibility(Ux0Path);

    public static Visibility TexturesHintVisibility => HintVisibility(TexturesPath);

    public ICommand BrowseRootCommand { get; }

    public ICommand BrowseUx0Command { get; }

    public ICommand BrowseTexturesCommand { get; }

    private EmulatorPathsViewModel()
    {
        Config.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(OutputFoldersConfig.VitaPatchEmuRootPath):
                    OnPropertyChanged(nameof(RootPath));
                    OnPropertyChanged(nameof(RootHintVisibility));
                    break;
                case nameof(OutputFoldersConfig.VitaPatchEmuUx0Path):
                    OnPropertyChanged(nameof(Ux0Path));
                    OnPropertyChanged(nameof(Ux0HintVisibility));
                    break;
                case nameof(OutputFoldersConfig.VitaPatchEmuTexturesPath):
                    OnPropertyChanged(nameof(TexturesPath));
                    OnPropertyChanged(nameof(TexturesHintVisibility));
                    break;
            }
        };

        BrowseRootCommand = new RelayCommand(_ => BrowseRoot());
        BrowseUx0Command = new RelayCommand(_ => Browse(Loc.S.HintVita3kUx0Folder, path => Ux0Path = path));
        BrowseTexturesCommand = new RelayCommand(_ => Browse(Loc.S.HintVita3kTexturesFolder, path => TexturesPath = path));
    }

    public static void BrowseRoot() => Browse(Loc.S.HintVita3kFolder, path => RootPath = path);

    public static EmulatorTarget? TryResolve(Action<string, LogLevel> log)
    {
        if (string.IsNullOrWhiteSpace(RootPath) && string.IsNullOrWhiteSpace(Ux0Path))
            BrowseRoot();

        try
        {
            return EmulatorTargetResolver.Resolve(RootPath, Ux0Path, TexturesPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            log(Loc.S.LogError(ex.Message), LogLevel.Error);

            return null;
        }
    }

    private static Visibility HintVisibility(string? path) => string.IsNullOrWhiteSpace(path) ? Visibility.Visible : Visibility.Collapsed;

    private static void Browse(string description, Action<string> apply)
    {
        var dlg = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
        {
            Description = description,
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog() == true)
            apply(dlg.SelectedPath);
    }
}