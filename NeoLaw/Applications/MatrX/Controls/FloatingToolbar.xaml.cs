using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MatrX.Controls
{
    /// <summary>
    /// Interaction logic for FloatingToolbar.xaml
    /// </summary>
    public partial class FloatingToolbar : UserControl
    {
        private Point _lastMousePosition;
        private bool _isDragging = false;
        private bool _isMinimized = false;
        private int _expandedHeight = 230;
        
        /// <summary>
        /// Event raised when the dashboard button is clicked
        /// </summary>
        public event EventHandler<RoutedEventArgs> DashboardClicked;
        
        /// <summary>
        /// Event raised when the calendar button is clicked
        /// </summary>
        public event EventHandler<RoutedEventArgs> CalendarClicked;
        
        /// <summary>
        /// Event raised when the contacts button is clicked
        /// </summary>
        public event EventHandler<RoutedEventArgs> ContactsClicked;
        
        /// <summary>
        /// Event raised when the tasks button is clicked
        /// </summary>
        public event EventHandler<RoutedEventArgs> TasksClicked;
        
        /// <summary>
        /// Event raised when the settings button is clicked
        /// </summary>
        public event EventHandler<RoutedEventArgs> SettingsClicked;
        
        /// <summary>
        /// Event raised when the toolbar is moved
        /// </summary>
        public event EventHandler<RoutedEventArgs> ToolbarMoved;
        
        /// <summary>
        /// Initializes a new instance of the FloatingToolbar class
        /// </summary>
        public FloatingToolbar()
        {
            InitializeComponent();
            
            VerticalAlignment = VerticalAlignment.Top;
            HorizontalAlignment = HorizontalAlignment.Right;
            
            // Set up mouse events for dragging
            PreviewMouseMove += FloatingToolbar_PreviewMouseMove;
            PreviewMouseUp += FloatingToolbar_PreviewMouseUp;
            
            _expandedHeight = 230; // Default height, will be updated on load
        }
        
        /// <summary>
        /// Updates the toolbar size constraints
        /// </summary>
        private void UpdateSizeConstraints()
        {
            if (Parent is Panel panel)
            {
                Margin = new Thickness(0, Math.Max(0, Math.Min(Margin.Top, panel.ActualHeight - ActualHeight)), 
                                      Math.Max(0, Math.Min(Margin.Right, panel.ActualWidth - ActualWidth)), 0);
            }
        }
        
        /// <summary>
        /// Handles the mouse down event on the border
        /// </summary>
        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Parent is UIElement parent)
            {
                _lastMousePosition = e.GetPosition(parent);
                CaptureMouse();
                _isDragging = true;
                e.Handled = true;
            }
        }
        
        /// <summary>
        /// Handles the mouse move event
        /// </summary>
        private void FloatingToolbar_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging && e.LeftButton == MouseButtonState.Pressed)
            {
                if (Parent is UIElement parent)
                {
                    Point currentPosition = e.GetPosition(parent);
                    
                    double deltaX = currentPosition.X - _lastMousePosition.X;
                    double deltaY = currentPosition.Y - _lastMousePosition.Y;
                    
                    Margin = new Thickness(Margin.Left + deltaX, Margin.Top + deltaY, 
                                          Margin.Right - deltaX, Margin.Bottom - deltaY);
                    
                    _lastMousePosition = currentPosition;
                    
                    UpdateSizeConstraints();
                    
                    e.Handled = true;
                    ToolbarMoved?.Invoke(this, new RoutedEventArgs());
                }
            }
        }
        
        /// <summary>
        /// Handles the mouse up event
        /// </summary>
        private void FloatingToolbar_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                ReleaseMouseCapture();
                _isDragging = false;
                _lastMousePosition = new Point(0, 0);
                e.Handled = true;
            }
        }
        
        /// <summary>
        /// Handles the minimize button click event
        /// </summary>
        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isMinimized)
            {
                // Expand the toolbar
                DoubleAnimation animation = new DoubleAnimation
                {
                    From = ActualHeight,
                    To = _expandedHeight,
                    Duration = TimeSpan.FromSeconds(0.3),
                    EasingFunction = new QuadraticEase
                    {
                        EasingMode = EasingMode.EaseOut
                    }
                };
                
                BeginAnimation(HeightProperty, animation);
                MinimizeButton.Content = "≡";
                MinimizeButton.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
                _isMinimized = false;
                
                ToolsPanel.Visibility = Visibility.Visible;
            }
            else
            {
                // Minimize the toolbar
                DoubleAnimation animation = new DoubleAnimation
                {
                    From = ActualHeight,
                    To = 30,
                    Duration = TimeSpan.FromSeconds(0.3),
                    EasingFunction = new QuadraticEase
                    {
                        EasingMode = EasingMode.EaseOut
                    }
                };
                
                BeginAnimation(HeightProperty, animation);
                MinimizeButton.Content = "≡";
                MinimizeButton.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#AAAAAA"));
                _isMinimized = true;
                
                ToolsPanel.Visibility = Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Handles the dashboard button click event
        /// </summary>
        private void DashboardButton_Click(object sender, RoutedEventArgs e)
        {
            DashboardClicked?.Invoke(this, e);
        }
        
        /// <summary>
        /// Handles the calendar button click event
        /// </summary>
        private void CalendarButton_Click(object sender, RoutedEventArgs e)
        {
            CalendarClicked?.Invoke(this, e);
        }
        
        /// <summary>
        /// Handles the contacts button click event
        /// </summary>
        private void ContactsButton_Click(object sender, RoutedEventArgs e)
        {
            ContactsClicked?.Invoke(this, e);
        }
        
        /// <summary>
        /// Handles the tasks button click event
        /// </summary>
        private void TasksButton_Click(object sender, RoutedEventArgs e)
        {
            TasksClicked?.Invoke(this, e);
        }
        
        /// <summary>
        /// Handles the settings button click event
        /// </summary>
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsClicked?.Invoke(this, e);
        }
    }
}
