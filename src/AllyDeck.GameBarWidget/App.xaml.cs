using System;
using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace AllyDeck.GameBarWidget
{
    sealed partial class App : Application
    {
        private XboxGameBarWidget _widget;

        public App()
        {
            InitializeComponent();
            Suspending += OnSuspending;
            Resuming += OnResuming;
            UnhandledException += (s, e) => WidgetLog.Write("unhandled exception: " + e.Exception);
        }

        /// <summary>当前 Game Bar 小组件实例（独立启动调试时为 null）。</summary>
        public static XboxGameBarWidget CurrentWidget { get; private set; }

        /// <summary>
        /// Game Bar 通过 ms-gamebarwidget 协议激活小组件（Xbox Game Bar SDK 文档的标准写法）。
        /// </summary>
        protected override void OnActivated(IActivatedEventArgs args)
        {
            XboxGameBarWidgetActivatedEventArgs widgetArgs = null;
            if (args.Kind == ActivationKind.Protocol)
            {
                var protocolArgs = args as IProtocolActivatedEventArgs;
                if (protocolArgs != null && protocolArgs.Uri != null &&
                    string.Equals(protocolArgs.Uri.Scheme, "ms-gamebarwidget", StringComparison.OrdinalIgnoreCase))
                {
                    widgetArgs = args as XboxGameBarWidgetActivatedEventArgs;
                }
            }

            if (widgetArgs == null)
            {
                WidgetLog.Write("OnActivated ignored, kind=" + args.Kind);
                return;
            }

            WidgetLog.Write("widget activated, launch=" + widgetArgs.IsLaunchActivation + ", extId=" + widgetArgs.AppExtensionId);
            if (widgetArgs.IsLaunchActivation)
            {
                var rootFrame = new Frame();
                Window.Current.Content = rootFrame;

                _widget = new XboxGameBarWidget(widgetArgs, Window.Current.CoreWindow, rootFrame);
                CurrentWidget = _widget;
                rootFrame.Navigate(typeof(WidgetPage), _widget);

                Window.Current.Closed += WidgetWindow_Closed;
                Window.Current.Activate();
            }
        }

        private void WidgetWindow_Closed(object sender, Windows.UI.Core.CoreWindowEventArgs e)
        {
            WidgetLog.Write("widget window closed");
            _widget = null;
            CurrentWidget = null;
            Window.Current.Closed -= WidgetWindow_Closed;
        }

        /// <summary>
        /// 从开始菜单直接启动时也显示同一个页面，方便不经过 Game Bar 排查问题。
        /// </summary>
        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            var rootFrame = Window.Current.Content as Frame;
            if (rootFrame == null)
            {
                rootFrame = new Frame();
                Window.Current.Content = rootFrame;
            }

            if (!e.PrelaunchActivated)
            {
                if (rootFrame.Content == null)
                {
                    rootFrame.Navigate(typeof(WidgetPage), null);
                }
                Window.Current.Activate();
            }
        }

        /// <summary>
        /// 进程内 AppService：HaloDeck.exe 连接 com.allydeck.bridge 时走到这里。
        /// </summary>
        protected override void OnBackgroundActivated(BackgroundActivatedEventArgs args)
        {
            base.OnBackgroundActivated(args);
            HostBridge.OnBackgroundActivated(args.TaskInstance);
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            var deferral = e.SuspendingOperation.GetDeferral();
            WidgetLog.Write("suspending");
            deferral.Complete();
        }

        private void OnResuming(object sender, object e)
        {
            WidgetLog.Write("resuming");
            HostBridge.EnsureConnectedInBackground("resume");
        }
    }
}
