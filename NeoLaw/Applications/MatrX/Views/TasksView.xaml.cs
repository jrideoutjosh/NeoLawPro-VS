using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

using MatrX.ViewModels;

namespace MatrX.Views
{
    /// <summary>
    /// Interaction logic for TasksView.xaml
    /// </summary>
    public partial class TasksView : UserControl
    {
        public TasksView()
        {
            InitializeComponent();
            
            // Set the DataContext to an instance of TasksViewModel
            this.DataContext = new TasksViewModel();
        }
    }
}
