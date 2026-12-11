using System;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using LinkshellNameColor.Models;

namespace LinkshellNameColor.Services
{
    public unsafe class AutoScanService : IDisposable
    {
        private readonly IGameInteropProvider gameInteropProvider;
        private readonly IFramework framework;
        private readonly Configuration configuration;
        private readonly LinkshellManager linkshellManager;
        private readonly NamePlateService namePlateService;
        private readonly IPluginLog log;

        private Hook<InfoProxyLinkshellMember.Delegates.EndRequest>? linkshellMembersHook;
        private Hook<InfoProxyCrossWorldLinkshellMember.Delegates.EndRequest>? crossWorldLinkshellMembersHook;

        public AutoScanService(IGameInteropProvider gameInteropProvider, IFramework framework, Configuration configuration, LinkshellManager linkshellManager, NamePlateService namePlateService, IPluginLog log)
        {
            this.gameInteropProvider = gameInteropProvider;
            this.framework = framework;
            this.configuration = configuration;
            this.linkshellManager = linkshellManager;
            this.namePlateService = namePlateService;
            this.log = log;

            if (!TryCreateHooks())
            {
                this.framework.Update += OnFrameworkUpdate;
            }
        }

        private void OnFrameworkUpdate(IFramework framework)
        {
            if (TryCreateHooks())
            {
                this.framework.Update -= OnFrameworkUpdate;
            }
        }

        private bool TryCreateHooks()
        {
            var linkshellMembers = InfoProxyLinkshellMember.Instance();
            var crossWorldLinkshellMembers = InfoProxyCrossWorldLinkshellMember.Instance();
            if (linkshellMembers == null || crossWorldLinkshellMembers == null) return false;

            linkshellMembersHook = gameInteropProvider.HookFromAddress<InfoProxyLinkshellMember.Delegates.EndRequest>(
                (nint)linkshellMembers->VirtualTable->EndRequest, OnLinkshellMembersLoaded);
            crossWorldLinkshellMembersHook = gameInteropProvider.HookFromAddress<InfoProxyCrossWorldLinkshellMember.Delegates.EndRequest>(
                (nint)crossWorldLinkshellMembers->VirtualTable->EndRequest, OnCrossWorldLinkshellMembersLoaded);

            linkshellMembersHook.Enable();
            crossWorldLinkshellMembersHook.Enable();
            return true;
        }

        // Other social lists can share the same EndRequest function, so each detour checks which list finished loading.
        private void OnLinkshellMembersLoaded(InfoProxyLinkshellMember* proxy)
        {
            linkshellMembersHook!.Original(proxy);
            if (proxy == InfoProxyLinkshellMember.Instance())
            {
                ScanLoadedList(LinkshellType.StandardLinkshell);
            }
        }

        private void OnCrossWorldLinkshellMembersLoaded(InfoProxyCrossWorldLinkshellMember* proxy)
        {
            crossWorldLinkshellMembersHook!.Original(proxy);
            if (proxy == InfoProxyCrossWorldLinkshellMember.Instance())
            {
                ScanLoadedList(LinkshellType.CrossWorldLinkshell);
            }
        }

        private void ScanLoadedList(LinkshellType type)
        {
            if (!configuration.AutoScanMemberLists) return;

            try
            {
                if (linkshellManager.ScanOpenMemberList(type) > 0)
                {
                    namePlateService.RequestRedraw();
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "AutoScanService: Error while scanning a loaded member list.");
            }
        }

        public void Dispose()
        {
            this.framework.Update -= OnFrameworkUpdate;
            linkshellMembersHook?.Dispose();
            crossWorldLinkshellMembersHook?.Dispose();
        }
    }
}
